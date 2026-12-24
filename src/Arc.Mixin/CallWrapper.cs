using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class CallWrapper
{
    private readonly Importer _import;
    private readonly TargetResolver _resolver;

    public CallWrapper(Importer import, TargetResolver resolver)
    {
        _import = import;
        _resolver = resolver;
    }

    public void Wrap(MethodContext c, CallSite site, List<Instr> before, List<Instr> after)
    {
        CheckSite(site);
        Instr skip = Instr.Op(OpCodes.Nop);
        List<Instr> handlers = new List<Instr>();
        int receiver = -1;
        int result = -1;
        foreach (Injection hook in site.Hooks)
        {
            if (hook.Kind != InjectionKind.WrapCall)
                continue;
            Module mod = hook.Mod.Module;
            MethodSig handler = hook.Signature;
            List<string> operands = OperandsOf(hook, handler, site);
            int context = _resolver.CheckHandler(hook, "wrap", operands, "bool");
            if (site.Receiver != null && receiver < 0)
                receiver = c.AddLocal(_import.ImportSig(mod, handler.Params[0]));
            if (site.ValueName != null && result < 0)
                result = c.AddLocal(site.Value ?? _import.ImportSig(mod, handler.Params[operands.Count - 1].Inner));
            LoadOperands(c, site, receiver, result, handlers);
            c.LoadArgs(handlers, handler, operands.Count, context);
            c.LoadLocals(handlers, hook);
            handlers.Add(Instr.Tok(OpCodes.Call, _import.ImportMethod(mod, hook.Handler)));
            handlers.Add(Instr.Jump(OpCodes.Brfalse, skip));
            c.NeedStack(operands.Count + context + hook.LocalCount + 1);
        }

        for (int i = site.Params.Length - 1; i >= 0; --i)
            before.Add(Instr.Int(OpCodes.Stloc, site.ArgumentLocal(c, i)));
        if (receiver >= 0)
            before.Add(Instr.Int(OpCodes.Stloc, receiver));
        if (result >= 0)
            Clear(c, result, before);
        before.AddRange(handlers);
        if (receiver >= 0)
            before.Add(Instr.Int(OpCodes.Ldloc, receiver));
        for (int i = 0; i < site.Params.Length; ++i)
            before.Add(Instr.Int(OpCodes.Ldloc, site.ArgumentLocal(c, i)));
        if (result >= 0)
            after.Add(Instr.Int(OpCodes.Stloc, result));
        after.Add(skip);
        if (result >= 0)
            after.Add(Instr.Int(OpCodes.Ldloc, result));
    }

    private static void CheckSite(CallSite site)
    {
        string owner = site.Selected(InjectionKind.WrapCall);
        if (site.Constrained)
            throw new WeaveException(owner + ": a constrained call cannot be wrapped");
        if (site.Value != null && site.Value.Kind == SigKind.ByRef)
            throw new WeaveException(owner + ": a call that returns a reference cannot be wrapped");
    }

    private static List<string> OperandsOf(Injection hook, MethodSig handler, CallSite site)
    {
        List<string> operands = new List<string>();
        if (site.Receiver != null)
            operands.Add(ReceiverOf(hook, handler, site));
        for (int i = 0; i < site.Params.Length; ++i)
            operands.Add(site.Params[i].Kind == SigKind.ByRef ? site.ParamNames[i] : site.ParamNames[i] + "&");
        if (site.ValueName != null)
            operands.Add(site.ValueName + "&");
        return operands;
    }

    private static string ReceiverOf(Injection hook, MethodSig handler, CallSite site)
    {
        if (handler.Params.Length == 0)
            return site.Receiver;
        SigType taken = handler.Params[0];
        bool byRef = taken.Kind == SigKind.ByRef;
        if ((byRef ? taken.Inner : taken).IsReference == byRef)
            throw new WeaveException(hook.Where + ": pass a struct receiver by ref and a class receiver by value");
        if (taken.Describe(hook.Mod.Module) == "object")
            return "object";
        return byRef ? site.Receiver + "&" : site.Receiver;
    }

    private static void LoadOperands(MethodContext c, CallSite site, int receiver, int result, List<Instr> code)
    {
        if (receiver >= 0)
            code.Add(Instr.Int(OpCodes.Ldloc, receiver));
        for (int i = 0; i < site.Params.Length; ++i)
            code.Add(Instr.Int(site.Params[i].Kind == SigKind.ByRef ? OpCodes.Ldloc : OpCodes.Ldloca,
                site.ArgumentLocal(c, i)));
        if (result >= 0)
            code.Add(Instr.Int(OpCodes.Ldloca, result));
    }

    private void Clear(MethodContext c, int local, List<Instr> code)
    {
        SigType type = c.Locals[local];
        if (type.IsStruct)
        {
            code.Add(Instr.Int(OpCodes.Ldloca, local));
            code.Add(Instr.Tok(OpCodes.Initobj, type.Kind == SigKind.ValueType ? type.Token : _import.TypeSpec(type)));
            return;
        }

        code.Add(Instr.Op(type.IsReference ? OpCodes.Ldnull : ZeroOf(type)));
        if (type.IsNative)
            code.Add(Instr.Op(OpCodes.ConvU));
        code.Add(Instr.Int(OpCodes.Stloc, local));
    }

    private static ushort ZeroOf(SigType type)
    {
        return type.Element switch
        {
            SigType.Long or SigType.ULong => OpCodes.LdcI8,
            SigType.Float => OpCodes.LdcR4,
            SigType.Double => OpCodes.LdcR8,
            _ => OpCodes.LdcI40
        };
    }
}
