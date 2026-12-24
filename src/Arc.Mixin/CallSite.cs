using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class CallSite
{
    private readonly int[] _locals;

    private CallSite(Instr instruction, int parameters)
    {
        Instruction = instruction;
        Params = new SigType[parameters];
        ParamNames = new string[parameters];
        _locals = new int[parameters];
    }

    public Instr Instruction { get; }
    public bool IsFieldWrite => Instruction.Code == OpCodes.Stfld || Instruction.Code == OpCodes.Stsfld;
    public Instr Anchor { get; private set; }
    public bool Constrained { get; private set; }
    public string Receiver { get; private set; }
    public SigType[] Params { get; }
    public string[] ParamNames { get; }
    public SigType Value { get; private set; }
    public string ValueName { get; private set; }
    public List<Injection> Hooks { get; } = new List<Injection>();

    public static CallSite Read(Module game, MethodBody body, Instr instruction)
    {
        CallSite site;
        if (OpCodes.OperandOf(instruction.Code) != Operand.Token || instruction.Code == OpCodes.Ldstr)
            site = new CallSite(instruction, 0) { ValueName = ConstantType(instruction) };
        else
            site = OfMember(game, instruction);
        site.Anchor = instruction;
        for (int i = body.Code.IndexOf(instruction) - 1; i >= 0 && OpCodes.IsPrefix(body.Code[i].Code); --i)
        {
            site.Anchor = body.Code[i];
            site.Constrained |= site.Anchor.Code == OpCodes.Constrained;
        }

        return site;
    }

    public int ArgumentLocal(MethodContext c, int index)
    {
        if (_locals[index] == 0)
            _locals[index] = c.AddLocal(Params[index]) + 1;
        return _locals[index] - 1;
    }

    public string Selected(InjectionKind kind)
    {
        foreach (Injection hook in Hooks)
            if (hook.Kind == kind)
                return hook.Where;
        return null;
    }

    private static CallSite OfMember(Module game, Instr instruction)
    {
        GameMember member = GameMember.Read(game, instruction.TokenValue);
        if (member.Method == null)
        {
            SigType field = member.Resolve(member.Field);
            if (instruction.Code == OpCodes.Stfld || instruction.Code == OpCodes.Stsfld)
            {
                CallSite write = new CallSite(instruction, 1);
                write.Params[0] = field;
                write.ParamNames[0] = field.Describe(game);
                if (instruction.Code == OpCodes.Stfld)
                    write.Receiver = member.OwnerType;
                return write;
            }

            return new CallSite(instruction, 0) { Value = field, ValueName = field.Describe(game) };
        }

        CallSite site = new CallSite(instruction, member.Method.Params.Length);
        for (int i = 0; i < site.Params.Length; ++i)
        {
            site.Params[i] = member.Resolve(member.Method.Params[i]);
            site.ParamNames[i] = site.Params[i].Describe(game);
        }

        if (instruction.Code == OpCodes.Newobj)
        {
            site.ValueName = member.OwnerType;
            return site;
        }

        if (member.Method.HasThis)
            site.Receiver = member.OwnerType;
        if (member.Method.Return.IsVoid)
            return site;
        site.Value = member.Resolve(member.Method.Return);
        site.ValueName = site.Value.Describe(game);
        return site;
    }

    private static string ConstantType(Instr instruction)
    {
        return instruction.Code switch
        {
            OpCodes.Ldstr => "string",
            OpCodes.LdcR4 => "float",
            OpCodes.LdcR8 => "double",
            OpCodes.LdcI8 or OpCodes.ConvI8 or OpCodes.ConvU8 => "long",
            _ => "int"
        };
    }
}
