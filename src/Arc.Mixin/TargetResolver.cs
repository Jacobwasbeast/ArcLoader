using System.Collections.Generic;
using System.Text;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class TargetResolver
{
    private readonly Module _game;

    public TargetResolver(Module game)
    {
        _game = game;
    }

    private static string SimpleName(string full)
    {
        int at = full.LastIndexOfAny(new[] { '.', '/' });
        return at >= 0 ? full.Substring(at + 1) : full;
    }

    private static bool SameTypeName(string written, string actual)
    {
        return written == actual || written == SimpleName(actual);
    }

    private static bool ParamsMatch(string written, Module m, SigType[] ps)
    {
        string inner = written.Trim();
        if (inner.Length == 0)
            return ps.Length == 0;
        string[] parts = SplitTop(inner);
        if (parts.Length != ps.Length)
            return false;
        for (int i = 0; i < parts.Length; ++i)
            if (!SameTypeName(parts[i].Trim(), ps[i].Describe(m)))
                return false;
        return true;
    }

    private static string[] SplitTop(string s)
    {
        List<string> parts = new List<string>();
        int depth = 0;
        int start = 0;
        for (int i = 0; i < s.Length; ++i)
        {
            char c = s[i];
            if (c == '<' || c == '[')
                ++depth;
            else if (c == '>' || c == ']')
                --depth;
            else if (c == ',' && depth == 0)
            {
                parts.Add(s.Substring(start, i - start));
                start = i + 1;
            }
        }

        parts.Add(s.Substring(start));
        return parts.ToArray();
    }

    private bool IsValueTypeToken(uint token)
    {
        if (Token.Table(token) != TableId.TypeDef)
            return false;
        TypeInfo t = _game.TypeOf(token);
        if (Token.IsNil(t.Extends))
            return false;
        string b = _game.TypeName(t.Extends);
        return (b == "System.ValueType" || b == "System.Enum") && t.FullName != "System.Enum";
    }

    private string SelfName(TypeInfo owner)
    {
        int n = _game.Image.RowCount(TableId.GenericParam);
        for (uint i = 1; i <= n; ++i)
            if (_game.Image.Row(TableId.GenericParam, i)[2] == owner.Token)
                throw new WeaveException(owner.FullName + " is generic; mixins into generic types are not supported");
        return IsValueTypeToken(owner.Token) ? owner.FullName + "&" : owner.FullName;
    }

    private bool HandlerFits(Injection inj, uint target, bool allowRef)
    {
        Module mm = inj.Mod.Module;
        MethodSig h = inj.Signature;
        MethodSig t = _game.MethodSignature(target);
        switch (inj.Kind)
        {
            case InjectionKind.Redirect:
            case InjectionKind.WrapCall:
                return true;
            case InjectionKind.Overwrite:
                return h.Params.Length == ArgCount(t) && h.Return.Describe(mm) == t.Return.Describe(_game) &&
                       ArgsFit(mm, h, 0, h.Params.Length, target, false);
            case InjectionKind.Inject:
                break;
            default:
                return h.Params.Length > 0 && h.Return.Describe(mm) == h.Params[0].Describe(mm) &&
                       ArgsFit(mm, h, 1, h.Params.Length - 1, target, allowRef);
        }

        int count = h.Params.Length - (t.Return.IsVoid ? 1 : 2);
        if (count < (t.HasThis ? 1 : 0) || !h.Return.IsVoid || !ArgsFit(mm, h, 0, count, target, allowRef))
            return false;
        return h.Params[count].Describe(mm) == "Arc.CallbackInfo&" &&
               (t.Return.IsVoid || h.Params[count + 1].Describe(mm) == t.Return.Describe(_game) + "&");
    }

    private static int ArgCount(MethodSig sig)
    {
        return sig.Params.Length + (sig.HasThis ? 1 : 0);
    }

    private bool ArgsFit(Module mod, MethodSig handler, int start, int count, uint target, bool allowRef)
    {
        MethodSig t = _game.MethodSignature(target);
        int self = t.HasThis ? 1 : 0;
        if (count != 0 && count != self && count != ArgCount(t))
            return false;
        for (int i = 0; i < count; ++i)
        {
            string taken = handler.Params[start + i].Describe(mod);
            string passed = i < self
                ? SelfName(_game.Types[(int)_game.MethodOwner(target) - 1])
                : t.Params[i - self].Describe(_game);
            bool untyped = i < self && taken == "object";
            if (taken != passed && !untyped && !(allowRef && i >= self && taken == passed + "&"))
                return false;
        }

        return true;
    }

    public int CheckHandler(Injection hook, string role, List<string> operands, string returned)
    {
        Module mod = hook.Mod.Module;
        MethodSig handler = hook.Signature;
        int context = handler.Params.Length - operands.Count;
        if (context < 0)
            throw new WeaveException(hook.Where + ": " + role + " handler takes " + handler.Params.Length + " parameters, the call passes " +
                                     operands.Count);
        for (int i = 0; i < operands.Count; ++i)
        {
            string taken = handler.Params[i].Describe(mod);
            if (operands[i] != null && taken != operands[i] && !IsGenericPlaceholder(operands[i]))
                throw new WeaveException(hook.Where + ": " + role + " handler parameter " + (i + 1) + " is " + taken + ", the call passes " +
                                         operands[i]);
        }

        if (handler.Return.Describe(mod) != returned && !IsGenericPlaceholder(returned))
            throw new WeaveException(hook.Where + ": " + role + " handler must return " + returned);
        if (!ArgsFit(mod, handler, operands.Count, context, hook.TargetMethod, true))
            throw new WeaveException(hook.Where + ": " + role + " handler takes " + context + " parameters after the call's " +
                                     operands.Count + "; add the target instance, or the instance and every argument of " +
                                     _game.MethodKey(hook.TargetMethod));
        return context;
    }

    private static bool IsGenericPlaceholder(string type)
    {
        return type.IndexOf('!') >= 0;
    }

    public uint? ResolveTarget(Injection inj)
    {
        TypeInfo type = _game.FindType(inj.TargetType);
        if (type == null)
            throw new WeaveException("target type " + inj.TargetType + " does not exist");
        string name = inj.Method;
        string sig = null;
        int paren = name.IndexOf('(');
        if (paren >= 0)
        {
            if (!name.EndsWith(")"))
                throw new WeaveException("bad method selector " + inj.Method);
            sig = name.Substring(paren + 1, name.Length - paren - 2);
            name = name.Substring(0, paren);
        }

        List<uint> named = new List<uint>();
        for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
            if (_game.MethodName(row) == name)
                named.Add(row);
        if (named.Count == 0)
        {
            if (inj.OptionalTarget)
                return null;
            throw new WeaveException("method " + name + " is not on " + type.FullName);
        }

        List<uint> chosen = new List<uint>();
        if (sig != null)
        {
            for (int i = 0; i < named.Count; ++i)
                if (ParamsMatch(sig, _game, _game.MethodSignature(named[i]).Params))
                    chosen.Add(named[i]);
        }
        else if (named.Count == 1)
            chosen.Add(named[0]);
        else
        {
            chosen = named.FindAll(row => HandlerFits(inj, row, false));
            if (chosen.Count == 0)
                chosen = named.FindAll(row => HandlerFits(inj, row, true));
        }

        if (chosen.Count == 0)
        {
            if (sig != null && inj.OptionalTarget)
                return null;
            throw new WeaveException("no overload of " + type.FullName + "::" + inj.Method + " matches the handler");
        }

        if (chosen.Count > 1)
            throw new WeaveException(type.FullName + "::" + name + " is overloaded; give its parameters, such as \"" +
                                     name + "(int)\"");
        uint target = chosen[0];
        if (!HandlerFits(inj, target, true))
            throw new WeaveException("handler signature does not fit " + _game.MethodKey(target) +
                                     ExpectedShape(inj, target));
        inj.ExtendedArguments = !HandlerFits(inj, target, false);
        return target;
    }

    private string ExpectedShape(Injection inj, uint target)
    {
        MethodSig t = _game.MethodSignature(target);
        TypeInfo owner = _game.Types[(int)_game.MethodOwner(target) - 1];
        if (inj.Kind != InjectionKind.Overwrite && inj.Kind != InjectionKind.Inject)
            return "; expected static T (T value), optionally followed by the target instance and its arguments";
        StringBuilder sb = new StringBuilder("; expected static ");
        sb.Append(inj.Kind == InjectionKind.Overwrite ? t.Return.Describe(_game) : "void");
        sb.Append(" (");
        bool first = true;
        if (t.HasThis)
        {
            sb.Append(SelfName(owner)).Append(" self");
            first = false;
        }

        for (int i = 0; i < t.Params.Length; ++i)
        {
            sb.Append(first ? "" : ", ").Append(t.Params[i].Describe(_game));
            first = false;
        }

        if (inj.Kind == InjectionKind.Inject)
        {
            sb.Append(first ? "" : ", ").Append("ref Arc.CallbackInfo ci");
            if (!t.Return.IsVoid)
                sb.Append(", ref ").Append(t.Return.Describe(_game)).Append(" result");
        }

        sb.Append(')');
        return sb.ToString();
    }

    private sealed class CallTarget
    {
        public string Owner { get; set; }
        public string Name { get; set; }
        public string Params { get; set; }
    }

    private static CallTarget ParseCallTarget(string text)
    {
        int sep = text.IndexOf("::");
        if (sep < 0)
            throw new WeaveException("call target must be written Type::method, got " + text);
        CallTarget t = new CallTarget { Owner = text.Substring(0, sep) };
        string rest = text.Substring(sep + 2);
        int paren = rest.IndexOf('(');
        if (paren >= 0)
        {
            if (!rest.EndsWith(")"))
                throw new WeaveException("bad call target " + text);
            t.Params = rest.Substring(paren + 1, rest.Length - paren - 2);
            rest = rest.Substring(0, paren);
        }

        t.Name = rest;
        return t;
    }

    public List<Instr> ResolveSites(MethodBody body, Injection inj)
    {
        List<Instr> sites;
        if (inj.Kind == InjectionKind.ModifyConstant)
            sites = ConstantMatcher.Find(_game, body, inj.Constant);
        else if (inj.Target == null)
            throw new WeaveException("an Invoke injection needs Target = \"Type::method\"");
        else
        {
            CallTarget want = ParseCallTarget(inj.Target);
            sites = body.Code.FindAll(instruction => IsTarget(instruction, want, inj.Kind));
        }

        if (inj.From != null || inj.To != null)
            sites = Between(body, inj, sites);
        if (sites.Count == 0 && inj.MinMatches > 0 && inj.Target != null)
            throw new WeaveException(inj.Where + ": " + inj.Location + " matched 0, minimum is " + inj.MinMatches +
                                     SameNameElsewhere(body, inj.Target));
        inj.CheckMatches(sites.Count);
        return sites;
    }

    private string SameNameElsewhere(MethodBody body, string target)
    {
        string name = ParseCallTarget(target).Name;
        List<string> found = new List<string>();
        foreach (Instr instruction in body.Code)
        {
            if (!IsCall(instruction) && !IsField(instruction, InjectionKind.ModifyValue) &&
                !IsField(instruction, InjectionKind.WrapCall))
                continue;
            GameMember member = GameMember.Read(_game, instruction.TokenValue);
            string text = member.Owner + "::" + member.Name;
            if (member.Name == name && !found.Contains(text))
                found.Add(text);
        }

        return found.Count == 0 ? "" : "; the method uses " + string.Join(", ", found);
    }

    private List<Instr> Between(MethodBody body, Injection inj, List<Instr> sites)
    {
        int start = inj.From == null ? -1 : Boundary(body, inj, inj.From, 0);
        int end = inj.To == null ? body.Code.Count : Boundary(body, inj, inj.To, start + 1);
        return sites.FindAll(site =>
        {
            int at = body.Code.IndexOf(site);
            return at > start && at < end;
        });
    }

    private int Boundary(MethodBody body, Injection inj, string target, int start)
    {
        CallTarget want = ParseCallTarget(target);
        for (int i = start; i < body.Code.Count; ++i)
            if (IsCall(body.Code[i]) && Names(body.Code[i], want))
                return i;
        throw new WeaveException(inj.Where + ": no call to " + target + " to search from or to");
    }

    private static bool IsCall(Instr instruction)
    {
        return instruction.Code == OpCodes.Call || instruction.Code == OpCodes.Callvirt ||
               instruction.Code == OpCodes.Newobj;
    }

    private static bool IsField(Instr instruction, InjectionKind kind)
    {
        return kind switch
        {
            InjectionKind.ModifyValue => instruction.Code == OpCodes.Ldfld || instruction.Code == OpCodes.Ldsfld,
            InjectionKind.ModifyArgument or InjectionKind.WrapCall =>
                instruction.Code == OpCodes.Stfld || instruction.Code == OpCodes.Stsfld,
            _ => false
        };
    }

    private bool IsTarget(Instr instruction, CallTarget want, InjectionKind kind)
    {
        return (IsCall(instruction) || want.Params == null && IsField(instruction, kind)) && Names(instruction, want);
    }

    private bool Names(Instr instruction, CallTarget want)
    {
        GameMember member = GameMember.Read(_game, instruction.TokenValue);
        return want.Name == member.Name && SameTypeName(want.Owner, member.Owner) &&
               (want.Params == null || ParamsMatch(want.Params, _game, member.Method.Params));
    }
}
