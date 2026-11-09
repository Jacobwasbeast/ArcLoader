using System.Text;

namespace Arc.Metadata;

public static class Bytes
{
    public static ushort U16(byte[] b, int at)
    {
        return (ushort)(b[at] | (b[at + 1] << 8));
    }

    public static uint U32(byte[] b, int at)
    {
        return (uint)(b[at] | (b[at + 1] << 8) | (b[at + 2] << 16) | (b[at + 3] << 24));
    }

    public static ulong U64(byte[] b, int at)
    {
        return U32(b, at) | ((ulong)U32(b, at + 4) << 32);
    }

    public static void Put16(byte[] b, int at, uint v)
    {
        b[at] = (byte)v;
        b[at + 1] = (byte)(v >> 8);
    }

    public static void Put32(byte[] b, int at, uint v)
    {
        b[at] = (byte)v;
        b[at + 1] = (byte)(v >> 8);
        b[at + 2] = (byte)(v >> 16);
        b[at + 3] = (byte)(v >> 24);
    }

    public static uint Align(uint v, uint a)
    {
        return (v + a - 1) & ~(a - 1);
    }

    public static string Utf8(byte[] b, int at, int count)
    {
        return Encoding.UTF8.GetString(b, at, count);
    }

    public static bool Same(byte[] a, byte[] b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; ++i)
            if (a[i] != b[i])
                return false;
        return true;
    }
}
