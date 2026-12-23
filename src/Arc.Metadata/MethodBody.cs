using System.Collections.Generic;

namespace Arc.Metadata;

public sealed class MethodBody
{
    public int MaxStack { get; set; }
    public bool InitLocals { get; set; }
    public uint LocalSig { get; set; }
    public List<Instr> Code { get; } = new List<Instr>();
    public List<EhClause> Clauses { get; } = new List<EhClause>();

    public static MethodBody Read(Image image, uint rva)
    {
        byte[] f = image.File;
        int at = image.RvaToOffset(rva);
        MethodBody body = new MethodBody();
        int codeSize;
        int codeAt;
        bool more = false;
        byte first = f[at];
        if ((first & 3) == 2)
        {
            codeSize = first >> 2;
            codeAt = at + 1;
            body.MaxStack = 8;
        }
        else if ((first & 3) == 3)
        {
            uint flags = (uint)(Bytes.U16(f, at) & 0xFFF);
            int headerSize = (f[at + 1] >> 4) * 4;
            body.MaxStack = Bytes.U16(f, at + 2);
            codeSize = (int)Bytes.U32(f, at + 4);
            body.LocalSig = Bytes.U32(f, at + 8);
            body.InitLocals = (flags & 0x10) != 0;
            more = (flags & 0x8) != 0;
            codeAt = at + headerSize;
        }
        else
            throw new MetadataException(image.Name + ": bad method header");

        Dictionary<int, Instr> byOffset = new Dictionary<int, Instr>();
        List<int> branchTargets = new List<int>();
        int p = codeAt;
        int end = codeAt + codeSize;
        while (p < end)
        {
            Instr ins = new Instr();
            ins.Offset = p - codeAt;
            ushort code = f[p++];
            if (code == 0xFE)
                code = (ushort)(0xFE00 | f[p++]);
            ins.Code = code;
            switch (OpCodes.OperandOf(code))
            {
                case Operand.None:
                    break;
                case Operand.ShortVar:
                case Operand.U1:
                    ins.Value = f[p];
                    p += 1;
                    break;
                case Operand.I1:
                    ins.Value = (sbyte)f[p];
                    p += 1;
                    break;
                case Operand.Var:
                    ins.Value = Bytes.U16(f, p);
                    p += 2;
                    break;
                case Operand.I4:
                    ins.Value = (int)Bytes.U32(f, p);
                    p += 4;
                    break;
                case Operand.Token:
                    ins.Value = Bytes.U32(f, p);
                    p += 4;
                    break;
                case Operand.I8:
                    ins.Value = (long)Bytes.U64(f, p);
                    p += 8;
                    break;
                case Operand.R4:
                    ins.Value = Bytes.U32(f, p);
                    ins.Real = System.BitConverter.Int32BitsToSingle((int)Bytes.U32(f, p));
                    p += 4;
                    break;
                case Operand.R8:
                    ins.Value = (long)Bytes.U64(f, p);
                    ins.Real = System.BitConverter.Int64BitsToDouble((long)Bytes.U64(f, p));
                    p += 8;
                    break;
                case Operand.ShortBranch:
                {
                    int d = (sbyte)f[p];
                    p += 1;
                    ins.Value = p - codeAt + d;
                    break;
                }
                case Operand.Branch:
                {
                    int d = (int)Bytes.U32(f, p);
                    p += 4;
                    ins.Value = p - codeAt + d;
                    break;
                }
                case Operand.Switch:
                {
                    int n = (int)Bytes.U32(f, p);
                    p += 4;
                    int baseOffset = p - codeAt + n * 4;
                    long[] raw = new long[n];
                    for (int i = 0; i < n; ++i)
                        raw[i] = baseOffset + (int)Bytes.U32(f, p + i * 4);
                    p += n * 4;
                    ins.Targets = new Instr[n];
                    ins.SwitchRaw = raw;
                    break;
                }
            }

            byOffset[ins.Offset] = ins;
            body.Code.Add(ins);
        }

        Instr endMarker = new Instr { Code = OpCodes.Nop, Offset = codeSize };
        byOffset[codeSize] = endMarker;
        for (int i = 0; i < body.Code.Count; ++i)
        {
            Instr ins = body.Code[i];
            Operand o = OpCodes.OperandOf(ins.Code);
            if (o == Operand.Branch || o == Operand.ShortBranch)
                ins.Target = Lookup(byOffset, (int)ins.Value, image);
            else if (o == Operand.Switch)
            {
                for (int k = 0; k < ins.SwitchRaw.Length; ++k)
                    ins.Targets[k] = Lookup(byOffset, (int)ins.SwitchRaw[k], image);
                ins.SwitchRaw = null;
            }
        }

        if (more)
        {
            int s = (end + 3) & ~3;
            while (true)
            {
                byte kind = f[s];
                bool fat = (kind & 0x40) != 0;
                bool again = (kind & 0x80) != 0;
                int dataSize = fat ? (int)(Bytes.U32(f, s) >> 8) : f[s + 1];
                int count = fat ? (dataSize - 4) / 24 : (dataSize - 4) / 12;
                for (int i = 0; i < count; ++i)
                {
                    EhClause c = new EhClause();
                    uint tryOff, tryLen, hOff, hLen, extra;
                    if (fat)
                    {
                        int e = s + 4 + i * 24;
                        c.Flags = Bytes.U32(f, e);
                        tryOff = Bytes.U32(f, e + 4);
                        tryLen = Bytes.U32(f, e + 8);
                        hOff = Bytes.U32(f, e + 12);
                        hLen = Bytes.U32(f, e + 16);
                        extra = Bytes.U32(f, e + 20);
                    }
                    else
                    {
                        int e = s + 4 + i * 12;
                        c.Flags = Bytes.U16(f, e);
                        tryOff = Bytes.U16(f, e + 2);
                        tryLen = f[e + 4];
                        hOff = Bytes.U16(f, e + 5);
                        hLen = f[e + 7];
                        extra = Bytes.U32(f, e + 8);
                    }

                    c.TryStart = Lookup(byOffset, (int)tryOff, image);
                    c.TryEnd = Lookup(byOffset, (int)(tryOff + tryLen), image);
                    c.HandlerStart = Lookup(byOffset, (int)hOff, image);
                    c.HandlerEnd = Lookup(byOffset, (int)(hOff + hLen), image);
                    if ((c.Flags & 1) != 0)
                        c.FilterStart = Lookup(byOffset, (int)extra, image);
                    else if (c.Flags == 0)
                        c.ClassToken = extra;
                    body.Clauses.Add(c);
                }

                s += dataSize;
                if (!again)
                    break;
                s = (s + 3) & ~3;
            }
        }

        if (byOffset[codeSize] == endMarker)
        {
            bool used = false;
            for (int i = 0; i < body.Clauses.Count && !used; ++i)
            {
                EhClause c = body.Clauses[i];
                used = c.TryEnd == endMarker || c.HandlerEnd == endMarker;
            }

            for (int i = 0; i < body.Code.Count && !used; ++i)
                used = body.Code[i].Target == endMarker;
            if (used)
                body.EndMarker = endMarker;
        }

        return body;
    }

    public Instr EndMarker { get; set; }

    private static Instr Lookup(Dictionary<int, Instr> byOffset, int offset, Image image)
    {
        if (!byOffset.TryGetValue(offset, out Instr ins))
            throw new MetadataException(image.Name + ": branch into the middle of an instruction at " + offset);
        return ins;
    }

    private static int SizeOf(Instr ins)
    {
        int size = ins.Code >= 0xFE00 ? 2 : 1;
        switch (OpCodes.OperandOf(ins.Code))
        {
            case Operand.ShortVar:
            case Operand.U1:
            case Operand.I1:
                return size + 1;
            case Operand.Var:
                return size + 2;
            case Operand.I4:
            case Operand.Token:
            case Operand.R4:
            case Operand.Branch:
                return size + 4;
            case Operand.I8:
            case Operand.R8:
                return size + 8;
            case Operand.ShortBranch:
                return size + 1;
            case Operand.Switch:
                return size + 4 + ins.Targets.Length * 4;
        }

        return size;
    }

    public byte[] Encode()
    {
        _index = null;
        for (int i = 0; i < Code.Count; ++i)
            Code[i].Code = OpCodes.LongForm(Code[i].Code);
        int offset = 0;
        for (int i = 0; i < Code.Count; ++i)
        {
            Code[i].Offset = offset;
            offset += SizeOf(Code[i]);
        }

        int codeSize = offset;
        if (EndMarker != null)
            EndMarker.Offset = codeSize;
        ByteBuffer code = new ByteBuffer();
        for (int i = 0; i < Code.Count; ++i)
        {
            Instr ins = Code[i];
            if (ins.Code >= 0xFE00)
            {
                code.U8(0xFE);
                code.U8((uint)(ins.Code & 0xFF));
            }
            else
                code.U8(ins.Code);

            int next = ins.Offset + SizeOf(ins);
            switch (OpCodes.OperandOf(ins.Code))
            {
                case Operand.ShortVar:
                case Operand.U1:
                case Operand.I1:
                    code.U8((uint)ins.Value & 0xFF);
                    break;
                case Operand.Var:
                    code.U16((uint)ins.Value & 0xFFFF);
                    break;
                case Operand.I4:
                case Operand.Token:
                case Operand.R4:
                    code.U32((uint)ins.Value);
                    break;
                case Operand.I8:
                case Operand.R8:
                    code.U64((ulong)ins.Value);
                    break;
                case Operand.Branch:
                    code.U32((uint)(OffsetOf(ins.Target) - next));
                    break;
                case Operand.ShortBranch:
                    throw new MetadataException("short branch left after relaxation");
                case Operand.Switch:
                    code.U32((uint)ins.Targets.Length);
                    for (int k = 0; k < ins.Targets.Length; ++k)
                        code.U32((uint)(OffsetOf(ins.Targets[k]) - next));
                    break;
            }
        }

        ByteBuffer b = new ByteBuffer();
        uint flags = 0x3003;
        if (InitLocals)
            flags |= 0x10;
        if (Clauses.Count > 0)
            flags |= 0x8;
        b.U16(flags);
        b.U16((uint)MaxStack);
        b.U32((uint)codeSize);
        b.U32(LocalSig);
        b.Write(code.ToArray());
        if (Clauses.Count > 0)
        {
            b.AlignTo(4);
            b.U32(0x41 | (uint)((Clauses.Count * 24 + 4) << 8));
            for (int i = 0; i < Clauses.Count; ++i)
            {
                EhClause c = Clauses[i];
                int tryStart = OffsetOf(c.TryStart), tryEnd = OffsetOf(c.TryEnd);
                int hStart = OffsetOf(c.HandlerStart), hEnd = OffsetOf(c.HandlerEnd);
                b.U32(c.Flags);
                b.U32((uint)tryStart);
                b.U32((uint)(tryEnd - tryStart));
                b.U32((uint)hStart);
                b.U32((uint)(hEnd - hStart));
                if ((c.Flags & 1) != 0)
                    b.U32((uint)OffsetOf(c.FilterStart));
                else
                    b.U32(c.ClassToken);
            }
        }

        return b.ToArray();
    }

    private int OffsetOf(Instr ins)
    {
        if (ins == EndMarker && EndMarker != null)
            return EndMarker.Offset;
        int index = IndexOf(ins);
        if (index < 0)
            throw new MetadataException("branch to an instruction that is no longer in the body");
        return ins.Offset;
    }

    private Dictionary<Instr, int> _index;

    private int IndexOf(Instr ins)
    {
        if (_index == null || _index.Count != Code.Count)
        {
            _index = new Dictionary<Instr, int>();
            for (int i = 0; i < Code.Count; ++i)
                _index[Code[i]] = i;
        }

        return _index.TryGetValue(ins, out int at) ? at : -1;
    }

    public void Invalidate()
    {
        _index = null;
    }
}
