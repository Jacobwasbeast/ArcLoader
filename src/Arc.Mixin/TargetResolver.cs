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

    private bool HandlerFits(Injection inj, uint target)
    {
        Module mm = inj.Mod.Module;
        MethodSig h = mm.MethodSignature(inj.Handler);
        MethodSig t = _game.MethodSignature(target);
        TypeInfo owner = _game.Types[(int)_game.MethodOwner(target) - 1];
        List<string> expect = new List<string>();
        if (t.HasThis)
            expect.Add(SelfName(owner));
        if (inj.Kind == InjectionKind.Redirect)
            return true;
        for (int i = 0; i < t.Params.Length; ++i)
            expect.Add(t.Params[i].Describe(_game));
        if (inj.Kind == InjectionKind.Overwrite)
        {
            if (h.Params.Length != expect.Count || h.Return.Describe(mm) != t.Return.Describe(_game))
                return false;
            for (int i = 0; i < expect.Count; ++i)
                if (h.Params[i].Describe(mm) != expect[i] &&
                    !(i == 0 && t.HasThis && h.Params[0].Describe(mm) == "object"))
                    return false;
            return true;
        }

        int selfCount = t.HasThis ? 1 : 0;
        int tail = t.Return.IsVoid ? 1 : 2;
        bool withArgs = h.Params.Length == expect.Count + tail;
        bool withoutArgs = h.Params.Length == selfCount + tail;
        if (!withArgs && !withoutArgs)
            return false;
        int checkCount = withArgs ? expect.Count : selfCount;
        for (int i = 0; i < checkCount; ++i)
            if (h.Params[i].Describe(mm) != expect[i] && !(i == 0 && t.HasThis && h.Params[0].Describe(mm) == "object"))
                return false;
        if (h.Params[checkCount].Describe(mm) != "Arc.CallbackInfo&")
            return false;
        if (tail == 2 && h.Params[checkCount + 1].Describe(mm) != t.Return.Describe(_game) + "&")
            return false;
        return h.Return.IsVoid;
    }

    public uint ResolveTarget(Injection inj)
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
            throw new WeaveException("method " + name + " is not on " + type.FullName);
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
            for (int i = 0; i < named.Count; ++i)
                if (HandlerFits(inj, named[i]))
                    chosen.Add(named[i]);
        }

        if (chosen.Count == 0)
            throw new WeaveException("no overload of " + type.FullName + "::" + name + " matches the handler");
        if (chosen.Count > 1)
            throw new WeaveException(type.FullName + "::" + name + " is overloaded; give its parameters, such as \"" +
                                     name + "(int)\"");
        uint target = chosen[0];
        if (!HandlerFits(inj, target))
            throw new WeaveException("handler signature does not fit " + _game.MethodKey(target) +
                                     ExpectedShape(inj, target));
        return target;
    }

    private string ExpectedShape(Injection inj, uint target)
    {
        MethodSig t = _game.MethodSignature(target);
        TypeInfo owner = _game.Types[(int)_game.MethodOwner(target) - 1];
        StringBuilder sb = new StringBuilder("; expected static ");
        if (inj.Kind == InjectionKind.Overwrite)
            sb.Append(t.Return.Describe(_game));
        else if (inj.Kind == InjectionKind.Redirect)
            return "";
        else
            sb.Append("void");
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

    public void CalleeOf(uint token, out string owner, out string name, out MethodSig sig, out uint ownerToken)
    {
        Image image = _game.Image;
        TableId t = Token.Table(token);
        if (t == TableId.MethodSpec)
            token = image.Row(token)[0];
        t = Token.Table(token);
        if (t == TableId.MethodDef)
        {
            TypeInfo o = _game.Types[(int)_game.MethodOwner(Token.Row(token)) - 1];
            owner = o.FullName;
            ownerToken = o.Token;
            name = _game.MethodName(Token.Row(token));
            sig = _game.MethodSignature(Token.Row(token));
            return;
        }

        if (t == TableId.MemberRef)
        {
            uint[] r = image.Row(token);
            ownerToken = r[0];
            TableId pt = Token.Table(r[0]);
            if (pt == TableId.TypeSpec)
            {
                BlobReader b = image.Blob(image.Row(r[0])[0]);
                SigType spec = SigType.Read(ref b);
                owner = spec.Kind == SigKind.GenericInst ? _game.TypeName(spec.Inner.Token) : spec.Describe(_game);
            }
            else
                owner = _game.TypeName(r[0]);

            name = image.String(r[1]);
            BlobReader s = image.Blob(r[2]);
            sig = MethodSig.Read(ref s);
            return;
        }

        throw new WeaveException("unexpected call operand");
    }

    public List<Instr> ResolveSites(MethodBody body, Injection inj)
    {
        if (inj.Target == null)
            throw new WeaveException("an Invoke injection needs Target = \"Type::method\"");
        CallTarget want = ParseCallTarget(inj.Target);
        List<Instr> sites = new List<Instr>();
        for (int i = 0; i < body.Code.Count; ++i)
        {
            Instr ins = body.Code[i];
            if (ins.Code != OpCodes.Call && ins.Code != OpCodes.Callvirt && ins.Code != OpCodes.Newobj)
                continue;
            CalleeOf(ins.TokenValue, out string owner, out string name, out MethodSig sig, out _);
            if (!SameTypeName(want.Owner, owner) || want.Name != name)
                continue;
            if (want.Params != null && !ParamsMatch(want.Params, _game, sig.Params))
                continue;
            sites.Add(ins);
        }

        if (sites.Count == 0)
            throw new WeaveException("no call to " + inj.Target + " in the target method");
        if (inj.Ordinal >= sites.Count)
            throw new WeaveException("only " + sites.Count + " calls to " + inj.Target + ", Ordinal " + inj.Ordinal +
                                     " is out of range");
        return sites;
    }
}
