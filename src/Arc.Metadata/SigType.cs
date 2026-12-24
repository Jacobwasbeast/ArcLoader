using System.Collections.Generic;
using System.Text;

namespace Arc.Metadata;

public sealed class SigType
{
    public SigKind Kind { get; init; }
    public byte Element { get; init; }
    public uint Token { get; init; }
    public SigType Inner { get; init; }
    public SigType[] Args { get; init; }
    public uint Index { get; init; }
    public byte[] ArrayShape { get; init; }
    public MethodSig FnSig { get; init; }
    public uint[] Mods { get; private set; }
    public bool[] ModRequired { get; private set; }

    public const byte Long = 0x0A;
    public const byte ULong = 0x0B;
    public const byte Float = 0x0C;
    public const byte Double = 0x0D;

    public bool IsVoid => Kind == SigKind.Prim && Element == 0x01;

    public bool IsNative => Kind == SigKind.Ptr || Kind == SigKind.FnPtr ||
                            Kind == SigKind.Prim && (Element == 0x18 || Element == 0x19);

    public bool IsStruct => Kind == SigKind.ValueType ||
                            Kind == SigKind.GenericInst && Inner.Kind == SigKind.ValueType;

    public bool IsReference => Kind == SigKind.Prim
        ? Element == 0x0E || Element == 0x1C
        : !IsNative && !IsStruct && Kind != SigKind.ByRef;

    public bool IsOpen => Kind == SigKind.Var || Kind == SigKind.MVar || Inner?.IsOpen == true ||
                          Args != null && System.Array.Exists(Args, arg => arg.IsOpen);

    public static SigType Prim(byte element)
    {
        return new SigType { Kind = SigKind.Prim, Element = element };
    }

    public static SigType Read(ref BlobReader r)
    {
        List<uint> mods = null;
        List<bool> required = null;
        while (true)
        {
            byte e = r.Peek();
            if (e == 0x1F || e == 0x20)
            {
                r.Byte();
                if (mods == null)
                {
                    mods = new List<uint>();
                    required = new List<bool>();
                }

                required.Add(e == 0x1F);
                mods.Add(r.TypeDefOrRef());
                continue;
            }

            SigType t = ReadBare(ref r);
            if (mods != null)
            {
                t.Mods = mods.ToArray();
                t.ModRequired = required.ToArray();
            }

            return t;
        }
    }

    private static SigType ReadBare(ref BlobReader r)
    {
        {
            byte e = r.Byte();
            switch (e)
            {
                case 0x01:
                case 0x02:
                case 0x03:
                case 0x04:
                case 0x05:
                case 0x06:
                case 0x07:
                case 0x08:
                case 0x09:
                case 0x0A:
                case 0x0B:
                case 0x0C:
                case 0x0D:
                case 0x0E:
                case 0x16:
                case 0x18:
                case 0x19:
                case 0x1C:
                    return Prim(e);
                case 0x0F:
                    return new SigType { Kind = SigKind.Ptr, Inner = Read(ref r) };
                case 0x10:
                    return new SigType { Kind = SigKind.ByRef, Inner = Read(ref r) };
                case 0x11:
                    return new SigType { Kind = SigKind.ValueType, Token = r.TypeDefOrRef() };
                case 0x12:
                    return new SigType { Kind = SigKind.Class, Token = r.TypeDefOrRef() };
                case 0x13:
                    return new SigType { Kind = SigKind.Var, Index = r.Compressed() };
                case 0x1E:
                    return new SigType { Kind = SigKind.MVar, Index = r.Compressed() };
                case 0x1D:
                    return new SigType { Kind = SigKind.SzArray, Inner = Read(ref r) };
                case 0x14:
                {
                    SigType inner = Read(ref r);
                    int start = r.At;
                    uint rank = r.Compressed();
                    uint sizes = r.Compressed();
                    for (uint i = 0; i < sizes; ++i)
                        r.Compressed();
                    uint lows = r.Compressed();
                    for (uint i = 0; i < lows; ++i)
                        r.CompressedSigned();
                    byte[] shape = new byte[r.At - start];
                    System.Array.Copy(r.Data, start, shape, 0, shape.Length);
                    return new SigType { Kind = SigKind.Array, Inner = inner, ArrayShape = shape, Index = rank };
                }
                case 0x15:
                {
                    SigType open = Read(ref r);
                    uint n = r.Compressed();
                    SigType[] args = new SigType[n];
                    for (uint i = 0; i < n; ++i)
                        args[i] = Read(ref r);
                    return new SigType { Kind = SigKind.GenericInst, Inner = open, Args = args };
                }
                case 0x1B:
                    return new SigType { Kind = SigKind.FnPtr, FnSig = MethodSig.Read(ref r) };
                case 0x45:
                    return new SigType { Kind = SigKind.Pinned, Inner = Read(ref r) };
                case 0x41:
                    return new SigType { Kind = SigKind.Sentinel };
                default:
                    throw new MetadataException("unsupported signature element 0x" + e.ToString("x2"));
            }
        }
    }

    public void Write(ByteBuffer b, System.Func<uint, uint> map)
    {
        if (Mods != null)
            for (int i = 0; i < Mods.Length; ++i)
            {
                b.U8(ModRequired[i] ? 0x1Fu : 0x20u);
                b.Compressed(Schema.Encode(Coded.TypeDefOrRef, map(Mods[i])));
            }

        switch (Kind)
        {
            case SigKind.Prim:
                b.U8(Element);
                return;
            case SigKind.Ptr:
                b.U8(0x0F);
                Inner.Write(b, map);
                return;
            case SigKind.ByRef:
                b.U8(0x10);
                Inner.Write(b, map);
                return;
            case SigKind.ValueType:
            case SigKind.Class:
                b.U8(Kind == SigKind.ValueType ? 0x11u : 0x12u);
                b.Compressed(Schema.Encode(Coded.TypeDefOrRef, map(Token)));
                return;
            case SigKind.Var:
                b.U8(0x13);
                b.Compressed(Index);
                return;
            case SigKind.MVar:
                b.U8(0x1E);
                b.Compressed(Index);
                return;
            case SigKind.SzArray:
                b.U8(0x1D);
                Inner.Write(b, map);
                return;
            case SigKind.Array:
                b.U8(0x14);
                Inner.Write(b, map);
                b.Write(ArrayShape);
                return;
            case SigKind.GenericInst:
                b.U8(0x15);
                Inner.Write(b, map);
                b.Compressed((uint)Args.Length);
                for (int i = 0; i < Args.Length; ++i)
                    Args[i].Write(b, map);
                return;
            case SigKind.FnPtr:
                b.U8(0x1B);
                FnSig.Write(b, map);
                return;
            case SigKind.Pinned:
                b.U8(0x45);
                Inner.Write(b, map);
                return;
            case SigKind.Sentinel:
                b.U8(0x41);
                return;
        }
    }

    public SigType Substitute(SigType[] typeArgs, SigType[] methodArgs)
    {
        if (Kind == SigKind.Var || Kind == SigKind.MVar)
        {
            SigType[] args = Kind == SigKind.Var ? typeArgs : methodArgs;
            return args != null && Index < args.Length ? args[Index] : this;
        }

        SigType inner = Inner?.Substitute(typeArgs, methodArgs);
        SigType[] substituted = null;
        for (int i = 0; Args != null && i < Args.Length; ++i)
        {
            SigType arg = Args[i].Substitute(typeArgs, methodArgs);
            if (arg == Args[i])
                continue;
            substituted ??= (SigType[])Args.Clone();
            substituted[i] = arg;
        }

        if (inner == Inner && substituted == null)
            return this;
        return new SigType
        {
            Kind = Kind,
            Element = Element,
            Token = Token,
            Inner = inner,
            Args = substituted ?? Args,
            Index = Index,
            ArrayShape = ArrayShape,
            FnSig = FnSig,
            Mods = Mods,
            ModRequired = ModRequired
        };
    }

    public static string PrimName(byte e)
    {
        switch (e)
        {
            case 0x01: return "void";
            case 0x02: return "bool";
            case 0x03: return "char";
            case 0x04: return "sbyte";
            case 0x05: return "byte";
            case 0x06: return "short";
            case 0x07: return "ushort";
            case 0x08: return "int";
            case 0x09: return "uint";
            case 0x0A: return "long";
            case 0x0B: return "ulong";
            case 0x0C: return "float";
            case 0x0D: return "double";
            case 0x0E: return "string";
            case 0x16: return "System.TypedReference";
            case 0x18: return "nint";
            case 0x19: return "nuint";
            case 0x1C: return "object";
        }

        return "?";
    }

    public void Describe(StringBuilder sb, Module m)
    {
        switch (Kind)
        {
            case SigKind.Prim:
                sb.Append(PrimName(Element));
                return;
            case SigKind.Ptr:
                Inner.Describe(sb, m);
                sb.Append('*');
                return;
            case SigKind.ByRef:
                Inner.Describe(sb, m);
                sb.Append('&');
                return;
            case SigKind.ValueType:
            case SigKind.Class:
                sb.Append(m.TypeName(Token));
                return;
            case SigKind.Var:
                sb.Append('!').Append(Index);
                return;
            case SigKind.MVar:
                sb.Append("!!").Append(Index);
                return;
            case SigKind.SzArray:
                Inner.Describe(sb, m);
                sb.Append("[]");
                return;
            case SigKind.Array:
                Inner.Describe(sb, m);
                sb.Append('[').Append(',', (int)Index - 1).Append(']');
                return;
            case SigKind.GenericInst:
                Inner.Describe(sb, m);
                sb.Append('<');
                for (int i = 0; i < Args.Length; ++i)
                {
                    if (i > 0)
                        sb.Append(',');
                    Args[i].Describe(sb, m);
                }

                sb.Append('>');
                return;
            case SigKind.FnPtr:
                sb.Append("fnptr");
                return;
            case SigKind.Pinned:
                Inner.Describe(sb, m);
                return;
            case SigKind.Sentinel:
                sb.Append("...");
                return;
        }
    }

    public string Describe(Module m)
    {
        StringBuilder sb = new StringBuilder();
        Describe(sb, m);
        return sb.ToString();
    }
}
