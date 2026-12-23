namespace Arc.Metadata;

public struct BlobReader
{
    public byte[] Data { get; set; }
    public int At { get; set; }
    public int End { get; set; }

    public BlobReader(byte[] data, int at, int end)
    {
        Data = data;
        At = at;
        End = end;
    }

    public bool AtEnd => At >= End;

    public byte Byte()
    {
        if (At >= End)
            throw new MetadataException("blob overrun");
        return Data[At++];
    }

    public byte Peek()
    {
        if (At >= End)
            throw new MetadataException("blob overrun");
        return Data[At];
    }

    public uint Compressed()
    {
        byte b = Byte();
        if ((b & 0x80) == 0)
            return b;
        if ((b & 0xC0) == 0x80)
            return ((uint)(b & 0x3F) << 8) | Byte();
        uint v = (uint)(b & 0x1F) << 24;
        v |= (uint)Byte() << 16;
        v |= (uint)Byte() << 8;
        v |= Byte();
        return v;
    }

    public int CompressedSigned()
    {
        byte first = Peek();
        uint raw = Compressed();
        int bits = (first & 0x80) == 0 ? 7 : (first & 0xC0) == 0x80 ? 14 : 29;
        bool negative = (raw & 1) != 0;
        int value = (int)(raw >> 1);
        if (negative)
            value -= 1 << (bits - 1);
        return value;
    }

    public uint TypeDefOrRef()
    {
        uint v = Compressed();
        uint tag = v & 3;
        uint row = v >> 2;
        if (tag == 0)
            return Token.Make(TableId.TypeDef, row);
        if (tag == 1)
            return Token.Make(TableId.TypeRef, row);
        if (tag == 2)
            return Token.Make(TableId.TypeSpec, row);
        throw new MetadataException("bad TypeDefOrRef");
    }

    public uint U32()
    {
        uint v = Bytes.U32(Data, At);
        At += 4;
        return v;
    }

    public ushort U16()
    {
        ushort v = Bytes.U16(Data, At);
        At += 2;
        return v;
    }

    public string SerString()
    {
        if (Peek() == 0xFF)
        {
            At++;
            return null;
        }

        int n = (int)Compressed();
        string s = Bytes.Utf8(Data, At, n);
        At += n;
        return s;
    }
}
