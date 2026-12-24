using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class MethodWeaver
{
    private readonly Module _game;
    private readonly Importer _import;
    private readonly TargetResolver _resolver;
    private uint _callbackType;
    private uint _getCancelled;
    private uint _refusalCtor;

    public MethodWeaver(Module game, Importer import, TargetResolver resolver)
    {
        _game = game;
        _import = import;
        _resolver = resolver;
    }

    private void EnsureCallbackRefs()
    {
        if (_callbackType != 0)
            return;
        _callbackType = _import.ExternalType("Arc.Runtime", "Arc.CallbackInfo");
        byte[] getter = { 0x20, 0x00, 0x02 };
        string name = "get_" + nameof(CallbackInfo.Cancelled);
        _getCancelled = Token.Table(_callbackType) == TableId.TypeDef
            ? _import.LocalMethod(_callbackType, name, getter)
            : _import.MemberRef(_callbackType, name, getter);
    }

    private sealed class MethodContext
    {
        public MethodBody Body { get; set; }
        public List<SigType> Locals { get; set; }
        public MethodSig Sig { get; set; }
        public int ArgCount { get; set; }
        public int CallbackLocal { get; set; } = -1;
        public int ResultLocal { get; set; } = -1;
        public int ExtraStack { get; set; }
        public List<Instr> Epilogue { get; set; }
    }

    private int AddLocal(MethodContext c, SigType t)
    {
        c.Locals.Add(t);
        return c.Locals.Count - 1;
    }

    private int CallbackLocal(MethodContext c)
    {
        if (c.CallbackLocal < 0)
        {
            EnsureCallbackRefs();
            c.CallbackLocal = AddLocal(c, new SigType { Kind = SigKind.ValueType, Token = _callbackType });
        }

        return c.CallbackLocal;
    }

    private int ResultLocal(MethodContext c)
    {
        if (c.ResultLocal < 0)
            c.ResultLocal = AddLocal(c, c.Sig.Return);
        return c.ResultLocal;
    }

    public bool Weave(uint target, List<Injection> list)
    {
        Image image = _game.Image;
        uint[] row = image.Row(TableId.MethodDef, target);
        if (row[0] == 0)
            throw new WeaveException("method has no body");
        MethodContext c = new MethodContext();
        c.Body = MethodBody.Read(image, row[0]);
        c.Locals = LocalSig.Read(image, c.Body.LocalSig);
        c.Sig = _game.MethodSignature(target);
        c.ArgCount = c.Sig.Params.Length + (c.Sig.HasThis ? 1 : 0);
        int originalLocals = c.Locals.Count;

        Injection overwrite = null;
        for (int i = 0; i < list.Count; ++i)
            if (list[i].Kind == InjectionKind.Overwrite)
            {
                if (overwrite != null)
                    throw new WeaveException("overwritten by both " + overwrite.Where + " and " + list[i].Where);
                overwrite = list[i];
            }

        if (overwrite != null)
        {
            overwrite.CheckMatches(1);
            ApplyOverwrite(c, overwrite);
        }

        List<Instr> rets = new List<Instr>();
        for (int i = 0; i < c.Body.Code.Count; ++i)
            if (c.Body.Code[i].Code == OpCodes.Ret)
                rets.Add(c.Body.Code[i]);

        ApplyCallSites(c, list, overwrite);
        ApplyReturns(c, list, rets);

        List<Instr> head = new List<Instr>();
        for (int i = 0; i < list.Count; ++i)
            if (list[i].Kind == InjectionKind.Inject && list[i].At == At.Head)
            {
                list[i].CheckMatches(1);
                EmitHead(c, list[i], head);
            }
        if (!list.Exists(injection => injection.MatchCount != 0))
            return false;
        c.Body.Code.InsertRange(0, head);
        if (c.Epilogue != null)
        {
            Instr end = c.Body.EndMarker;
            if (end != null)
            {
                for (int i = 0; i < c.Body.Clauses.Count; ++i)
                {
                    EhClause cl = c.Body.Clauses[i];
                    if (cl.TryEnd == end)
                        cl.TryEnd = c.Epilogue[0];
                    if (cl.HandlerEnd == end)
                        cl.HandlerEnd = c.Epilogue[0];
                }

                for (int i = 0; i < c.Body.Code.Count; ++i)
                    if (c.Body.Code[i].Target == end)
                        c.Body.Code[i].Target = c.Epilogue[0];
                c.Body.EndMarker = null;
            }

            c.Body.Code.AddRange(c.Epilogue);
        }

        if (c.Locals.Count != originalLocals)
        {
            c.Body.LocalSig = _import.StandAloneSig(LocalSig.Write(c.Locals, x => x));
            c.Body.InitLocals = true;
        }

        c.Body.MaxStack = c.Body.MaxStack + c.ExtraStack + 4;
        c.Body.Invalidate();
        image.SetBody(target, c.Body.Encode());
        return true;
    }

    private void LoadArgs(MethodContext c, List<Instr> code)
    {
        for (int a = 0; a < c.ArgCount; ++a)
            code.Add(Instr.Int(OpCodes.Ldarg, a));
    }

    private int HandlerArgShape(Injection inj, out bool withArgs)
    {
        MethodSig h = inj.Mod.Module.MethodSignature(inj.Handler);
        MethodSig t = _game.MethodSignature(inj.TargetMethod);
        int tail = t.Return.IsVoid ? 1 : 2;
        int all = t.Params.Length + (t.HasThis ? 1 : 0);
        withArgs = h.Params.Length == all + tail;
        return h.Params.Length;
    }

    private void EmitHandlerCall(MethodContext c, Injection inj, List<Instr> code)
    {
        HandlerArgShape(inj, out bool withArgs);
        if (withArgs)
            LoadArgs(c, code);
        else if (c.Sig.HasThis)
            code.Add(Instr.Int(OpCodes.Ldarg, 0));
        code.Add(Instr.Int(OpCodes.Ldloca, CallbackLocal(c)));
        if (!c.Sig.Return.IsVoid)
            code.Add(Instr.Int(OpCodes.Ldloca, ResultLocal(c)));
        code.Add(Instr.Tok(OpCodes.Call, _import.ImportMethod(inj.Mod.Module, inj.Handler)));
        c.ExtraStack = System.Math.Max(c.ExtraStack, c.ArgCount + 2);
    }

    private void ResetCallback(MethodContext c, List<Instr> code)
    {
        code.Add(Instr.Int(OpCodes.Ldloca, CallbackLocal(c)));
        code.Add(Instr.Tok(OpCodes.Initobj, _callbackType));
    }

    private void EmitCancelCheck(MethodContext c, List<Instr> code, Instr resume)
    {
        code.Add(Instr.Int(OpCodes.Ldloca, CallbackLocal(c)));
        code.Add(Instr.Tok(OpCodes.Call, _getCancelled));
        code.Add(Instr.Jump(OpCodes.Brfalse, resume));
        if (c.Epilogue == null)
        {
            c.Epilogue = new List<Instr>();
            if (!c.Sig.Return.IsVoid)
                c.Epilogue.Add(Instr.Int(OpCodes.Ldloc, ResultLocal(c)));
            c.Epilogue.Add(Instr.Op(OpCodes.Ret));
        }

        code.Add(Instr.Jump(OpCodes.Leave, c.Epilogue[0]));
    }

    private void EmitHead(MethodContext c, Injection inj, List<Instr> head)
    {
        List<Instr> code = new List<Instr>();
        ResetCallback(c, code);
        EmitHandlerCall(c, inj, code);
        Instr resume = Instr.Op(OpCodes.Nop);
        EmitCancelCheck(c, code, resume);
        code.Add(resume);
        head.AddRange(code);
    }

    private void ApplyReturns(MethodContext c, List<Injection> hooks, List<Instr> returns)
    {
        List<Injection> handlers = null;
        foreach (Injection hook in hooks)
        {
            if (hook.Kind != InjectionKind.Inject || (hook.At != At.Return && hook.At != At.Tail))
                continue;
            hook.CheckMatches(hook.At == At.Tail && returns.Count > 0 ? 1 : returns.Count);
            handlers ??= new List<Injection>();
            handlers.Add(hook);
        }

        if (handlers == null)
            return;
        for (int index = 0; index < returns.Count; ++index)
        {
            List<Instr> code = null;
            foreach (Injection handler in handlers)
            {
                if (handler.At == At.Tail ? index != returns.Count - 1 : !handler.Selects(index))
                    continue;
                if (code == null)
                {
                    code = new List<Instr>();
                    if (!c.Sig.Return.IsVoid)
                        code.Add(Instr.Int(OpCodes.Stloc, ResultLocal(c)));
                }
                else
                {
                    Instr resume = Instr.Op(OpCodes.Nop);
                    EmitCancelCheck(c, code, resume);
                    code.Add(resume);
                }
                ResetCallback(c, code);
                EmitHandlerCall(c, handler, code);
            }

            if (code == null)
                continue;
            if (!c.Sig.Return.IsVoid)
                code.Add(Instr.Int(OpCodes.Ldloc, ResultLocal(c)));
            InsertBefore(c.Body, returns[index], code, true);
        }
    }

    private void ApplyOverwrite(MethodContext c, Injection inj)
    {
        List<Instr> code = c.Body.Code;
        code.Clear();
        LoadArgs(c, code);
        code.Add(Instr.Tok(OpCodes.Call, _import.ImportMethod(inj.Mod.Module, inj.Handler)));
        code.Add(Instr.Op(OpCodes.Ret));
        c.Body.Clauses.Clear();
        c.Body.EndMarker = null;
        c.ExtraStack = System.Math.Max(c.ExtraStack, c.ArgCount);
    }

    private static void InsertBefore(MethodBody body, Instr at, List<Instr> code, bool retarget)
    {
        if (code.Count == 0)
            return;
        int index = body.Code.IndexOf(at);
        if (index < 0)
            throw new WeaveException("insertion point vanished");
        Instr first = code[0];
        if (retarget)
        {
            for (int i = 0; i < body.Code.Count; ++i)
            {
                Instr ins = body.Code[i];
                if (ins.Target == at)
                    ins.Target = first;
                if (ins.Targets != null)
                    for (int k = 0; k < ins.Targets.Length; ++k)
                        if (ins.Targets[k] == at)
                            ins.Targets[k] = first;
            }

            for (int i = 0; i < body.Clauses.Count; ++i)
            {
                EhClause cl = body.Clauses[i];
                if (cl.TryStart == at)
                    cl.TryStart = first;
                if (cl.HandlerStart == at)
                    cl.HandlerStart = first;
                if (cl.FilterStart == at)
                    cl.FilterStart = first;
                if (cl.TryEnd == at)
                    cl.TryEnd = first;
                if (cl.HandlerEnd == at)
                    cl.HandlerEnd = first;
            }
        }

        body.Code.InsertRange(index, code);
    }

    private void ApplyCallSites(MethodContext c, List<Injection> hooks, Injection overwrite)
    {
        List<(Injection Hook, Instr Site)> calls = null;
        Dictionary<Instr, Injection> redirects = null;
        foreach (Injection hook in hooks)
        {
            if (hook.Kind != InjectionKind.Redirect && (hook.Kind != InjectionKind.Inject || hook.At != At.Invoke))
                continue;
            if (overwrite != null)
            {
                if (hook.MinMatches > 0)
                    throw new WeaveException(hook.Where + " targets " + hook.Target + " removed by " + overwrite.Where);
                hook.CheckMatches(0);
                continue;
            }

            List<Instr> sites = _resolver.ResolveSites(c.Body, hook);
            for (int i = 0; i < sites.Count; ++i)
            {
                if (!hook.Selects(i))
                    continue;
                Instr site = sites[i];
                if (hook.Kind == InjectionKind.Redirect)
                {
                    redirects ??= new Dictionary<Instr, Injection>();
                    if (redirects.TryGetValue(site, out Injection previous))
                        throw new WeaveException(hook.Target + " redirected by both " + previous.Where + " and " + hook.Where);
                    redirects.Add(site, hook);
                }

                calls ??= new List<(Injection, Instr)>();
                calls.Add((hook, site));
            }
        }

        if (calls == null)
            return;
        foreach (var call in calls)
            if (call.Hook.Kind == InjectionKind.Redirect)
                Redirect(c, call.Hook, call.Site);
        foreach (var call in calls)
            if (call.Hook.Kind == InjectionKind.Inject && !call.Hook.After)
                InjectAtCall(c, call.Hook, call.Site);
        for (int i = calls.Count - 1; i >= 0; --i)
        {
            var call = calls[i];
            if (call.Hook.Kind == InjectionKind.Inject && call.Hook.After)
                InjectAtCall(c, call.Hook, call.Site);
        }
    }

    private void Redirect(MethodContext c, Injection inj, Instr site)
    {
        int index = c.Body.Code.IndexOf(site);
        if (index > 0 && c.Body.Code[index - 1].Code == OpCodes.Constrained)
            throw new WeaveException("a constrained call cannot be redirected");
        _resolver.CalleeOf(site.TokenValue, out string owner, out _, out MethodSig sig, out _);
        Module mm = inj.Mod.Module;
        MethodSig h = mm.MethodSignature(inj.Handler);
        bool newobj = site.Code == OpCodes.Newobj;
        int expectCount = sig.Params.Length + (sig.HasThis && !newobj ? 1 : 0);
        if (h.Params.Length != expectCount)
            throw new WeaveException("redirect handler takes " + h.Params.Length + " parameters, the call passes " +
                                     expectCount);
        string ret = newobj ? owner : sig.Return.Describe(_game);
        if (h.Return.Describe(mm) != ret && !IsGenericPlaceholder(ret))
            throw new WeaveException("redirect handler must return " + ret);
        int offset = expectCount - sig.Params.Length;
        for (int i = 0; i < sig.Params.Length; ++i)
        {
            string passed = sig.Params[i].Describe(_game);
            string taken = h.Params[i + offset].Describe(mm);
            if (taken != passed && !IsGenericPlaceholder(passed))
                throw new WeaveException("redirect handler parameter " + (i + offset + 1) + " is " + taken +
                                         ", the call passes " + passed);
        }

        site.Code = OpCodes.Call;
        site.Value = _import.ImportMethod(mm, inj.Handler);
        c.ExtraStack = System.Math.Max(c.ExtraStack, 1);
    }

    private static bool IsGenericPlaceholder(string type)
    {
        return type.IndexOf('!') >= 0;
    }

    private bool InHandlerThatCannotLeave(MethodBody body, Instr site)
    {
        int at = body.Code.IndexOf(site);
        for (int i = 0; i < body.Clauses.Count; ++i)
        {
            EhClause cl = body.Clauses[i];
            int hs = IndexOrEnd(body, cl.HandlerStart), he = IndexOrEnd(body, cl.HandlerEnd);
            if ((cl.Flags == 2 || cl.Flags == 4) && at >= hs && at < he)
                return true;
            if (cl.FilterStart != null)
            {
                int fs = IndexOrEnd(body, cl.FilterStart);
                if (at >= fs && at < hs)
                    return true;
            }
        }

        return false;
    }

    private static int IndexOrEnd(MethodBody body, Instr ins)
    {
        if (ins == body.EndMarker)
            return body.Code.Count;
        int i = body.Code.IndexOf(ins);
        return i < 0 ? body.Code.Count : i;
    }

    private static Instr FirstPrefix(MethodBody body, Instr site)
    {
        int index = body.Code.IndexOf(site);
        while (index > 0 && OpCodes.IsPrefix(body.Code[index - 1].Code))
            --index;
        return body.Code[index];
    }

    private void InjectAtCall(MethodContext c, Injection inj, Instr site)
    {
        bool canLeave = !InHandlerThatCannotLeave(c.Body, site);
        List<Instr> code = new List<Instr>();
        ResetCallback(c, code);
        EmitHandlerCall(c, inj, code);
        Instr resume = Instr.Op(OpCodes.Nop);
        if (canLeave)
            EmitCancelCheck(c, code, resume);
        else
            EmitCancelRefusal(c, code, inj, resume);
        code.Add(resume);
        if (!inj.After)
        {
            InsertBefore(c.Body, FirstPrefix(c.Body, site), code, true);
            return;
        }

        int index = c.Body.Code.IndexOf(site);
        c.Body.Code.InsertRange(index + 1, code);
    }

    private void EmitCancelRefusal(MethodContext c, List<Instr> code, Injection inj, Instr resume)
    {
        if (_refusalCtor == 0)
        {
            uint ex = _import.ExternalType("System.Runtime", "System.InvalidOperationException");
            _refusalCtor = _import.MemberRef(ex, ".ctor", new byte[] { 0x20, 0x01, 0x01, 0x0E });
        }

        code.Add(Instr.Int(OpCodes.Ldloca, CallbackLocal(c)));
        code.Add(Instr.Tok(OpCodes.Call, _getCancelled));
        code.Add(Instr.Jump(OpCodes.Brfalse, resume));
        code.Add(Instr.Tok(OpCodes.Ldstr,
            _game.Image.AddUserString(inj.Where +
                                      " cancelled inside a finally or filter block, where the method cannot return")));
        code.Add(Instr.Tok(OpCodes.Newobj, _refusalCtor));
        code.Add(Instr.Op(OpCodes.Throw));
    }
}
