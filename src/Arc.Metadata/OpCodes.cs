namespace Arc.Metadata;

public static class OpCodes
{
    public const ushort Nop = 0x00,
        Ldarg0 = 0x02,
        Ldloc0 = 0x06,
        Stloc0 = 0x0A,
        LdargS = 0x0E,
        LdargaS = 0x0F,
        StargS = 0x10,
        LdlocS = 0x11,
        LdlocaS = 0x12,
        StlocS = 0x13,
        Ldnull = 0x14,
        LdcI4M1 = 0x15,
        LdcI40 = 0x16,
        LdcI48 = 0x1E,
        LdcI4S = 0x1F,
        LdcI4 = 0x20,
        LdcI8 = 0x21,
        LdcR4 = 0x22,
        LdcR8 = 0x23,
        Dup = 0x25,
        Pop = 0x26,
        Call = 0x28,
        Ret = 0x2A,
        BrS = 0x2B,
        Br = 0x38,
        BrfalseS = 0x2C,
        Brfalse = 0x39,
        BrtrueS = 0x2D,
        Brtrue = 0x3A,
        Switch = 0x45,
        ConvI8 = 0x6A,
        ConvU8 = 0x6E,
        Callvirt = 0x6F,
        ConvU = 0xE0,
        Ldobj = 0x71,
        Ldstr = 0x72,
        Newobj = 0x73,
        Castclass = 0x74,
        Isinst = 0x75,
        Throw = 0x7A,
        Ldfld = 0x7B,
        Ldflda = 0x7C,
        Stfld = 0x7D,
        Ldsfld = 0x7E,
        Ldsflda = 0x7F,
        Stsfld = 0x80,
        Stobj = 0x81,
        Box = 0x8C,
        Newarr = 0x8D,
        UnboxAny = 0xA5,
        Ldtoken = 0xD0,
        Endfinally = 0xDC,
        Leave = 0xDD,
        LeaveS = 0xDE,
        Ldarg = 0xFE09,
        Ldarga = 0xFE0A,
        Starg = 0xFE0B,
        Ldloc = 0xFE0C,
        Ldloca = 0xFE0D,
        Stloc = 0xFE0E,
        Initobj = 0xFE15,
        Constrained = 0xFE16,
        Ldftn = 0xFE06,
        Ldvirtftn = 0xFE07,
        Endfilter = 0xFE11,
        Unaligned = 0xFE12,
        Volatile = 0xFE13,
        Tail = 0xFE14,
        Readonly = 0xFE1E,
        Rethrow = 0xFE1A;

    private static readonly Operand[] s_one = BuildOne();
    private static readonly Operand[] s_two = BuildTwo();
    private static readonly bool[] s_validOne = BuildValidOne();
    private static readonly bool[] s_validTwo = BuildValidTwo();

    private static Operand[] BuildOne()
    {
        Operand[] o = new Operand[256];
        for (int i = 0x0E; i <= 0x13; ++i)
            o[i] = Operand.ShortVar;
        o[0x1F] = Operand.I1;
        o[0x20] = Operand.I4;
        o[0x21] = Operand.I8;
        o[0x22] = Operand.R4;
        o[0x23] = Operand.R8;
        o[0x27] = Operand.Token;
        o[0x28] = Operand.Token;
        o[0x29] = Operand.Token;
        for (int i = 0x2B; i <= 0x37; ++i)
            o[i] = Operand.ShortBranch;
        for (int i = 0x38; i <= 0x44; ++i)
            o[i] = Operand.Branch;
        o[0x45] = Operand.Switch;
        int[] tokens =
        {
            0x6F, 0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x79, 0x7B, 0x7C, 0x7D, 0x7E, 0x7F, 0x80, 0x81, 0x8C, 0x8D,
            0x8F, 0xA3, 0xA4, 0xA5, 0xC2, 0xC6, 0xD0
        };
        for (int i = 0; i < tokens.Length; ++i)
            o[tokens[i]] = Operand.Token;
        o[0xDD] = Operand.Branch;
        o[0xDE] = Operand.ShortBranch;
        return o;
    }

    private static Operand[] BuildTwo()
    {
        Operand[] o = new Operand[256];
        o[0x06] = Operand.Token;
        o[0x07] = Operand.Token;
        for (int i = 0x09; i <= 0x0E; ++i)
            o[i] = Operand.Var;
        o[0x12] = Operand.U1;
        o[0x15] = Operand.Token;
        o[0x16] = Operand.Token;
        o[0x19] = Operand.U1;
        o[0x1C] = Operand.Token;
        return o;
    }

    private static bool[] BuildValidOne()
    {
        bool[] v = new bool[256];
        for (int i = 0; i <= 0xE0; ++i)
            v[i] = true;
        int[] holes = { 0x24, 0x77, 0x78, 0xC4, 0xC5 };
        for (int i = 0; i < holes.Length; ++i)
            v[holes[i]] = false;
        for (int i = 0xA6; i <= 0xB2; ++i)
            v[i] = false;
        for (int i = 0xBB; i <= 0xC1; ++i)
            v[i] = false;
        for (int i = 0xC7; i <= 0xCF; ++i)
            v[i] = false;
        return v;
    }

    private static bool[] BuildValidTwo()
    {
        bool[] v = new bool[256];
        for (int i = 0; i <= 0x1E; ++i)
            v[i] = true;
        v[0x08] = false;
        v[0x10] = false;
        v[0x1B] = false;
        return v;
    }

    public static Operand OperandOf(ushort code)
    {
        if (code >= 0xFE00)
        {
            int low = code & 0xFF;
            if (!s_validTwo[low])
                throw new MetadataException("invalid opcode 0xFE" + low.ToString("x2"));
            return s_two[low];
        }

        if (code > 0xFF || !s_validOne[code])
            throw new MetadataException("invalid opcode 0x" + code.ToString("x2"));
        return s_one[code];
    }

    public static bool IsBranch(ushort code)
    {
        Operand o = OperandOf(code);
        return o == Operand.Branch || o == Operand.ShortBranch;
    }

    public static ushort LongForm(ushort code)
    {
        if (code >= 0x2B && code <= 0x37)
            return (ushort)(code + 13);
        if (code == LeaveS)
            return Leave;
        return code;
    }

    public static bool IsPrefix(ushort code)
    {
        return code == Unaligned || code == Volatile || code == Tail || code == Constrained || code == Readonly;
    }

    public static bool EndsBlock(ushort code)
    {
        return code == Ret || code == Br || code == BrS || code == Throw || code == Rethrow || code == Leave ||
               code == LeaveS
               || code == Endfinally || code == Endfilter || code == 0x27;
    }
}
