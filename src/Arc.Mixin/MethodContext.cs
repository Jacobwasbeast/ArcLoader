using System;
using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class MethodContext
{
    private readonly Module _game;
    private readonly int _declaredLocals;
    private int _resultLocal = -1;
    private bool _readsLocals;

    public MethodContext(Module game, uint target)
    {
        Target = target;
        Body = MethodBody.Read(game.Image, game.Image.Row(TableId.MethodDef, target)[0]);
        Locals = LocalSig.Read(game.Image, Body.LocalSig);
        Sig = game.MethodSignature(target);
        _game = game;
        _declaredLocals = Locals.Count;
    }

    public uint Target { get; }
    public MethodBody Body { get; }
    public List<SigType> Locals { get; }
    public MethodSig Sig { get; }
    public int SelfCount => Sig.HasThis ? 1 : 0;
    public int ArgCount => Sig.Params.Length + SelfCount;
    public int ExtraStack { get; private set; }
    public bool ChangedLocals => _readsLocals || Locals.Count != _declaredLocals;
    public List<Instr> Epilogue { get; private set; }

    public int ResultLocal
    {
        get
        {
            if (_resultLocal < 0)
                _resultLocal = AddLocal(Sig.Return);
            return _resultLocal;
        }
    }

    public int AddLocal(SigType type)
    {
        Locals.Add(type);
        return Locals.Count - 1;
    }

    public void NeedStack(int count)
    {
        ExtraStack = Math.Max(ExtraStack, count);
    }

    public void LoadArgs(List<Instr> code)
    {
        for (int i = 0; i < ArgCount; ++i)
            code.Add(Instr.Int(OpCodes.Ldarg, i));
    }

    public void LoadArgs(List<Instr> code, MethodSig handler, int start, int count)
    {
        for (int i = 0; i < count; ++i)
        {
            bool address = i >= SelfCount && handler.Params[start + i].Kind == SigKind.ByRef &&
                           Sig.Params[i - SelfCount].Kind != SigKind.ByRef;
            code.Add(Instr.Int(address ? OpCodes.Ldarga : OpCodes.Ldarg, i));
        }
    }

    public void LoadLocals(List<Instr> code, Injection hook)
    {
        if (hook.Locals == null)
            return;
        _readsLocals = true;
        foreach (LocalArgument local in hook.Locals)
        {
            try
            {
                code.Add(local.Load(_game, Locals, _declaredLocals));
            }
            catch (WeaveException error)
            {
                throw new WeaveException(hook.Where + ": " + error.Message);
            }
        }
    }

    public Instr ExitTarget()
    {
        if (Epilogue == null)
        {
            Epilogue = new List<Instr>();
            if (!Sig.Return.IsVoid)
                Epilogue.Add(Instr.Int(OpCodes.Ldloc, ResultLocal));
            Epilogue.Add(Instr.Op(OpCodes.Ret));
        }

        return Epilogue[0];
    }

    public void InsertAfter(Instr at, List<Instr> code)
    {
        Body.Code.InsertRange(Body.Code.IndexOf(at) + 1, code);
    }

    public void InsertBefore(Instr at, List<Instr> code)
    {
        if (code.Count == 0)
            return;
        int index = Body.Code.IndexOf(at);
        if (index < 0)
            throw new WeaveException("insertion point vanished");
        Retarget(at, code[0]);
        Body.Code.InsertRange(index, code);
    }

    private void Retarget(Instr at, Instr first)
    {
        foreach (Instr instruction in Body.Code)
        {
            if (instruction.Target == at)
                instruction.Target = first;
            for (int i = 0; instruction.Targets != null && i < instruction.Targets.Length; ++i)
                if (instruction.Targets[i] == at)
                    instruction.Targets[i] = first;
        }

        foreach (EhClause clause in Body.Clauses)
        {
            if (clause.TryStart == at)
                clause.TryStart = first;
            if (clause.HandlerStart == at)
                clause.HandlerStart = first;
            if (clause.FilterStart == at)
                clause.FilterStart = first;
            if (clause.TryEnd == at)
                clause.TryEnd = first;
            if (clause.HandlerEnd == at)
                clause.HandlerEnd = first;
        }
    }
}
