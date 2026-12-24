using System.Collections.Generic;

namespace Arc.Metadata;

public sealed class AttributeArgs
{
    public List<object> Fixed { get; } = new List<object>();
    public Dictionary<string, object> Named { get; set; } = new Dictionary<string, object>();

    public static AttributeArgs Read(Module m, CustomAttr a)
    {
        AttributeArgs args = new AttributeArgs();
        MethodSig ctor = m.AttributeCtorSig(a);
        BlobReader r = m.Image.Blob(a.Blob);
        if (r.AtEnd)
            return args;
        if (r.U16() != 1)
            throw new MetadataException("bad custom attribute prolog");
        for (int i = 0; i < ctor.Params.Length; ++i)
            args.Fixed.Add(ReadValue(m, ref r, ctor.Params[i]));
        if (r.At + 2 > r.End)
            return args;
        uint named = r.U16();
        for (uint i = 0; i < named; ++i)
        {
            r.Byte();
            byte type = r.Byte();
            string enumName = null;
            if (type == 0x55)
                enumName = r.SerString();
            string name = r.SerString();
            args.Named[name] = ReadElement(ref r, type, enumName);
        }

        return args;
    }

    private static object ReadValue(Module m, ref BlobReader r, SigType t)
    {
        if (t.Kind == SigKind.Prim)
            return ReadElement(ref r, t.Element, null);
        if (t.Kind == SigKind.Class && m.TypeName(t.Token) == "System.Type")
            return ReadElement(ref r, 0x50, null);
        if (t.Kind == SigKind.ValueType)
            return ReadElement(ref r, 0x08, null);
        if (t.Kind == SigKind.SzArray)
        {
            uint n = r.U32();
            if (n == 0xFFFFFFFF)
                return null;
            object[] items = new object[n];
            for (uint i = 0; i < n; ++i)
                items[i] = ReadValue(m, ref r, t.Inner);
            return items;
        }

        throw new MetadataException("unsupported attribute argument type");
    }

    private static object ReadElement(ref BlobReader r, byte type, string enumName)
    {
        switch (type)
        {
            case 0x02: return r.Byte() != 0;
            case 0x03: return (char)r.U16();
            case 0x04: return (sbyte)r.Byte();
            case 0x05: return r.Byte();
            case 0x06: return (short)r.U16();
            case 0x07: return r.U16();
            case 0x08: return (int)r.U32();
            case 0x09: return r.U32();
            case 0x0A: return ReadLong(ref r);
            case 0x0C: return System.BitConverter.Int32BitsToSingle((int)r.U32());
            case 0x0D: return System.BitConverter.Int64BitsToDouble(ReadLong(ref r));
            case 0x0E: return r.SerString();
            case 0x50: return r.SerString();
            case 0x55: return (int)r.U32();
        }

        throw new MetadataException("unsupported attribute element 0x" + type.ToString("x2"));
    }

    private static long ReadLong(ref BlobReader r)
    {
        uint low = r.U32();
        uint high = r.U32();
        return (long)(((ulong)high << 32) | low);
    }
}
