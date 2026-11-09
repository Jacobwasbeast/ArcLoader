namespace Arc.Metadata;

public sealed class ByteBuffer
{
    private byte[] mData = new byte[256];
    private int mLength;

    public int Length => mLength;

    public void Reserve(int extra)
    {
        if (mLength + extra <= mData.Length)
            return;
        int size = mData.Length * 2;
        while (size < mLength + extra)
            size *= 2;
        byte[] grown = new byte[size];
        System.Array.Copy(mData, grown, mLength);
        mData = grown;
    }

    public void U8(uint v)
    {
        Reserve(1);
        mData[mLength++] = (byte)v;
    }

    public void U16(uint v)
    {
        Reserve(2);
        Bytes.Put16(mData, mLength, v);
        mLength += 2;
    }

    public void U32(uint v)
    {
        Reserve(4);
        Bytes.Put32(mData, mLength, v);
        mLength += 4;
    }

    public void U64(ulong v)
    {
        U32((uint)v);
        U32((uint)(v >> 32));
    }

    public void Write(byte[] src)
    {
        Write(src, 0, src.Length);
    }

    public void Write(byte[] src, int at, int count)
    {
        Reserve(count);
        System.Array.Copy(src, at, mData, mLength, count);
        mLength += count;
    }

    public void Zeros(int count)
    {
        Reserve(count);
        for (int i = 0; i < count; ++i)
            mData[mLength + i] = 0;
        mLength += count;
    }

    public void AlignTo(int a)
    {
        while (mLength % a != 0)
            U8(0);
    }

    public void Compressed(uint v)
    {
        if (v < 0x80)
            U8(v);
        else if (v < 0x4000)
        {
            U8(0x80 | (v >> 8));
            U8(v & 0xFF);
        }
        else if (v < 0x20000000)
        {
            U8(0xC0 | (v >> 24));
            U8((v >> 16) & 0xFF);
            U8((v >> 8) & 0xFF);
            U8(v & 0xFF);
        }
        else
            throw new MetadataException("compressed integer too large");
    }

    public void PatchU32(int at, uint v)
    {
        Bytes.Put32(mData, at, v);
    }

    public byte[] ToArray()
    {
        byte[] result = new byte[mLength];
        System.Array.Copy(mData, result, mLength);
        return result;
    }
}
