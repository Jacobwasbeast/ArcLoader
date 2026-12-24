using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class CallSiteWeaver
{
    private readonly Module _game;
    private readonly Importer _import;
    private readonly TargetResolver _resolver;
    private readonly CallbackWriter _callbacks;
    private readonly CallWrapper _wrapper;

    public CallSiteWeaver(Module game, Importer import, TargetResolver resolver, CallbackWriter callbacks)
    {
        _game = game;
        _import = import;
        _resolver = resolver;
        _callbacks = callbacks;
        _wrapper = new CallWrapper(import, resolver);
    }

    public void Apply(MethodContext c, List<Injection> hooks, Injection overwrite)
    {
        List<CallSite> sites = null;
        foreach (Injection hook in hooks)
        {
            if (!hook.AtInstruction)
                continue;
            if (overwrite != null)
            {
                if (hook.MinMatches > 0)
                    throw new WeaveException(hook.Where + " targets " + hook.Site + " removed by " + overwrite.Where);
                hook.CheckMatches(0);
                continue;
            }

            List<Instr> found = _resolver.ResolveSites(c.Body, hook);
            sites ??= new List<CallSite>();
            for (int i = 0; i < found.Count; ++i)
                if (hook.Selects(i))
                {
                    CallSite site = SiteAt(c, sites, found[i]);
                    site.Hooks.Add(hook);
                    hook.IsFieldWrite |= site.IsFieldWrite;
                }
        }

        if (sites == null)
            return;
        foreach (CallSite site in sites)
            Weave(c, site);
    }

    private CallSite SiteAt(MethodContext c, List<CallSite> sites, Instr instruction)
    {
        foreach (CallSite site in sites)
            if (site.Instruction == instruction)
                return site;
        CallSite added = CallSite.Read(_game, c.Body, instruction);
        sites.Add(added);
        return added;
    }

    private void Weave(MethodContext c, CallSite site)
    {
        bool canLeave = CanLeave(c.Body, site.Instruction);
        List<Instr> before = new List<Instr>();
        List<Instr> after = new List<Instr>();
        List<Instr> outside = new List<Instr>();
        Injection redirect = null;
        if (site.Selected(InjectionKind.WrapCall) != null)
            _wrapper.Wrap(c, site, before, outside);
        foreach (Injection hook in site.Hooks)
            if (hook.Kind == InjectionKind.ModifyArgument)
                ModifyArgument(c, hook, site, before);
        foreach (Injection hook in site.Hooks)
        {
            if (hook.Kind == InjectionKind.Inject)
                Observe(c, hook, canLeave, hook.After ? after : before);
            else if (hook.Kind == InjectionKind.ModifyValue || hook.Kind == InjectionKind.ModifyConstant)
                ModifyValue(c, hook, site, outside);
            else if (hook.Kind == InjectionKind.Redirect)
            {
                if (redirect != null)
                    throw new WeaveException(hook.Target + " redirected by both " + redirect.Where + " and " + hook.Where);
                redirect = hook;
            }
        }

        if (redirect != null)
            Redirect(c, redirect, site, before);
        after.AddRange(outside);
        c.InsertBefore(site.Anchor, before);
        c.InsertAfter(site.Instruction, after);
    }

    private void Observe(MethodContext c, Injection hook, bool canLeave, List<Instr> code)
    {
        _callbacks.Call(c, hook, code);
        if (canLeave)
            _callbacks.LeaveWhenCancelled(c, code);
        else
            _callbacks.ThrowWhenCancelled(c, hook, code);
    }

    private void Redirect(MethodContext c, Injection hook, CallSite site, List<Instr> code)
    {
        if (site.Constrained)
            throw new WeaveException(hook.Where + ": a constrained call cannot be redirected");
        List<string> operands = new List<string>();
        if (site.Receiver != null)
            operands.Add(null);
        operands.AddRange(site.ParamNames);
        int context = _resolver.CheckHandler(hook, "redirect", operands, site.ValueName ?? "void");
        hook.ExtendedArguments = context != 0;
        c.LoadArgs(code, hook.Signature, operands.Count, context);
        c.LoadLocals(code, hook);
        site.Instruction.Code = OpCodes.Call;
        site.Instruction.Value = _import.ImportMethod(hook.Mod.Module, hook.Handler);
        c.NeedStack(context + hook.LocalCount + 1);
    }

    private void ModifyArgument(MethodContext c, Injection hook, CallSite site, List<Instr> code)
    {
        int argument = hook.Argument;
        if (argument >= site.Params.Length)
            throw new WeaveException(hook.Where + ": " + hook.Target + " takes " + site.Params.Length +
                                     " arguments, argument " + argument + " is out of range");
        for (int i = site.Params.Length - 1; i > argument; --i)
            code.Add(Instr.Int(OpCodes.Stloc, site.ArgumentLocal(c, i)));
        CallModifier(c, hook, "argument", site.ParamNames[argument], code);
        for (int i = argument + 1; i < site.Params.Length; ++i)
            code.Add(Instr.Int(OpCodes.Ldloc, site.ArgumentLocal(c, i)));
    }

    private void ModifyValue(MethodContext c, Injection hook, CallSite site, List<Instr> code)
    {
        if (site.ValueName == null)
            throw new WeaveException(hook.Where + ": " + hook.Target + " returns no value");
        CallModifier(c, hook, "value", site.ValueName, code);
    }

    private void CallModifier(MethodContext c, Injection hook, string role, string type, List<Instr> code)
    {
        int context = _resolver.CheckHandler(hook, role, new List<string> { type }, type);
        c.LoadArgs(code, hook.Signature, 1, context);
        c.LoadLocals(code, hook);
        code.Add(Instr.Tok(OpCodes.Call, _import.ImportMethod(hook.Mod.Module, hook.Handler)));
        c.NeedStack(context + hook.LocalCount + 1);
    }

    private static bool CanLeave(MethodBody body, Instr site)
    {
        int at = body.Code.IndexOf(site);
        foreach (EhClause clause in body.Clauses)
        {
            int start = IndexOrEnd(body, clause.HandlerStart);
            bool guarded = clause.Flags == 2 || clause.Flags == 4;
            if (guarded && at >= start && at < IndexOrEnd(body, clause.HandlerEnd))
                return false;
            if (clause.FilterStart != null && at >= IndexOrEnd(body, clause.FilterStart) && at < start)
                return false;
        }

        return true;
    }

    private static int IndexOrEnd(MethodBody body, Instr instruction)
    {
        int index = instruction == body.EndMarker ? -1 : body.Code.IndexOf(instruction);
        return index < 0 ? body.Code.Count : index;
    }
}
