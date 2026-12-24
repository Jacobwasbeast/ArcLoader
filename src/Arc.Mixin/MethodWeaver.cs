using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class MethodWeaver
{
    private readonly Module _game;
    private readonly Importer _import;
    private readonly CallbackWriter _callbacks;
    private readonly CallSiteWeaver _callSites;

    public MethodWeaver(Module game, Importer import, TargetResolver resolver)
    {
        _game = game;
        _import = import;
        _callbacks = new CallbackWriter(game, import);
        _callSites = new CallSiteWeaver(game, import, resolver, _callbacks);
    }

    public bool Weave(uint target, List<Injection> hooks)
    {
        if (_game.Image.Row(TableId.MethodDef, target)[0] == 0)
            throw new WeaveException("method has no body");
        MethodContext c = new MethodContext(_game, target);
        int originalLocals = c.Locals.Count;
        Injection overwrite = FindOverwrite(hooks);
        if (overwrite != null)
        {
            overwrite.CheckMatches(1);
            ApplyOverwrite(c, overwrite);
        }

        List<Instr> returns = c.Body.Code.FindAll(instruction => instruction.Code == OpCodes.Ret);
        _callSites.Apply(c, hooks, overwrite);
        ApplyReturns(c, hooks, returns);
        List<Instr> head = new List<Instr>();
        foreach (Injection hook in hooks)
            if (hook.Kind == InjectionKind.Inject && hook.At == At.Head)
            {
                hook.CheckMatches(1);
                _callbacks.Call(c, hook, head);
                _callbacks.LeaveWhenCancelled(c, head);
            }

        if (!hooks.Exists(hook => hook.MatchCount != 0))
            return false;
        c.Body.Code.InsertRange(0, head);
        AppendEpilogue(c);
        if (c.Locals.Count != originalLocals)
        {
            c.Body.LocalSig = _import.StandAloneSig(LocalSig.Write(c.Locals, x => x));
            c.Body.InitLocals = true;
        }

        c.Body.MaxStack = c.Body.MaxStack + c.ExtraStack + 4;
        c.Body.Invalidate();
        _game.Image.SetBody(target, c.Body.Encode());
        return true;
    }

    private static Injection FindOverwrite(List<Injection> hooks)
    {
        Injection overwrite = null;
        foreach (Injection hook in hooks)
        {
            if (hook.Kind != InjectionKind.Overwrite)
                continue;
            if (overwrite != null)
                throw new WeaveException("overwritten by both " + overwrite.Where + " and " + hook.Where);
            overwrite = hook;
        }

        return overwrite;
    }

    private void ApplyOverwrite(MethodContext c, Injection hook)
    {
        List<Instr> code = c.Body.Code;
        code.Clear();
        c.LoadArgs(code);
        code.Add(Instr.Tok(OpCodes.Call, _import.ImportMethod(hook.Mod.Module, hook.Handler)));
        code.Add(Instr.Op(OpCodes.Ret));
        c.Body.Clauses.Clear();
        c.Body.EndMarker = null;
        c.NeedStack(c.ArgCount);
    }

    private void ApplyReturns(MethodContext c, List<Injection> hooks, List<Instr> returns)
    {
        List<Injection> handlers = null;
        foreach (Injection hook in hooks)
        {
            if (hook.Kind != InjectionKind.Inject || (hook.At != At.Return && hook.At != At.Tail))
                continue;
            if (hook.At == At.Tail && returns.Count > 0)
            {
                hook.SkippedReturns = returns.Count - 1;
                hook.CheckMatches(1);
            }
            else
            {
                hook.CheckMatches(returns.Count);
            }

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
                if (code != null)
                    _callbacks.LeaveWhenCancelled(c, code);
                else
                {
                    code = new List<Instr>();
                    if (!c.Sig.Return.IsVoid)
                        code.Add(Instr.Int(OpCodes.Stloc, c.ResultLocal));
                }

                _callbacks.Call(c, handler, code);
            }

            if (code == null)
                continue;
            if (!c.Sig.Return.IsVoid)
                code.Add(Instr.Int(OpCodes.Ldloc, c.ResultLocal));
            c.InsertBefore(returns[index], code);
        }
    }

    private static void AppendEpilogue(MethodContext c)
    {
        if (c.Epilogue == null)
            return;
        Instr end = c.Body.EndMarker;
        if (end != null)
        {
            Instr first = c.Epilogue[0];
            foreach (EhClause clause in c.Body.Clauses)
            {
                if (clause.TryEnd == end)
                    clause.TryEnd = first;
                if (clause.HandlerEnd == end)
                    clause.HandlerEnd = first;
            }

            foreach (Instr instruction in c.Body.Code)
                if (instruction.Target == end)
                    instruction.Target = first;
            c.Body.EndMarker = null;
        }

        c.Body.Code.AddRange(c.Epilogue);
    }
}
