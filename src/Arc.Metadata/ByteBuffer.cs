namespace Arc.Metadata;

public sealed class ByteBuffer
{
    private byte[] _data;
    private int _length;

    public ByteBuffer() : this(256)
    {
    }

    public ByteBuffer(int capacity)
    {
        _data = new byte[capacity];
    }

    public int Length => _length;

    public void Reserve(int extra)
    {
        if (_length + extra <= _data.Length)
            return;
        int size = _data.Length * 2;
        while (size < _length + extra)
            size *= 2;
        byte[] grown = new byte[size];
        System.Array.Copy(_data, grown, _length);
        _data = grown;
    }

    public void Write(ByteBuffer src)
    {
        Write(src._data, 0, src._length);
    }

    public void U8(uint v)
    {
        Reserve(1);
        _data[_length++] = (byte)v;
    }

    public void U16(uint v)
    {
        Reserve(2);
        Bytes.Put16(_data, _length, v);
        _length += 2;
    }

    public void U32(uint v)
    {
        Reserve(4);
        Bytes.Put32(_data, _length, v);
        _length += 4;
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
        System.Array.Copy(src, at, _data, _length, count);
        _length += count;
    }

    public void Zeros(int count)
    {
        Reserve(count);
        for (int i = 0; i < count; ++i)
            _data[_length + i] = 0;
        _length += count;
    }

    public void AlignTo(int a)
    {
        while (_length % a != 0)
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
        Bytes.Put32(_data, at, v);
    }

    public byte[] Take()
    {
        return _length == _data.Length ? _data : ToArray();
    }

    public byte[] ToArray()
    {
        byte[] result = new byte[_length];
        System.Array.Copy(_data, result, _length);
        return result;
    }
}
