using System.Collections.Generic;

namespace Arc.Metadata;

public sealed class MethodSig
{
    public byte Convention { get; private set; }
    public uint GenericCount { get; private set; }
    public SigType Return { get; private set; }
    public SigType[] Params { get; private set; }

    public bool HasThis => (Convention & 0x20) != 0;
    public bool IsGeneric => (Convention & 0x10) != 0;

    public MethodSig WithoutLast(int count)
    {
        SigType[] kept = new SigType[Params.Length - count];
        System.Array.Copy(Params, kept, kept.Length);
        return new MethodSig { Convention = Convention, GenericCount = GenericCount, Return = Return, Params = kept };
    }

    public static MethodSig Read(ref BlobReader r)
    {
        MethodSig s = new MethodSig();
        s.Convention = r.Byte();
        if ((s.Convention & 0x10) != 0)
            s.GenericCount = r.Compressed();
        uint n = r.Compressed();
        s.Return = SigType.Read(ref r);
        List<SigType> ps = new List<SigType>();
        for (uint i = 0; i < n; ++i)
        {
            SigType p = SigType.Read(ref r);
            if (p.Kind == SigKind.Sentinel)
            {
                --i;
                continue;
            }

            ps.Add(p);
        }

        s.Params = ps.ToArray();
        return s;
    }

    public void Write(ByteBuffer b, System.Func<uint, uint> map)
    {
        b.U8(Convention);
        if ((Convention & 0x10) != 0)
            b.Compressed(GenericCount);
        b.Compressed((uint)Params.Length);
        Return.Write(b, map);
        for (int i = 0; i < Params.Length; ++i)
            Params[i].Write(b, map);
    }

    public byte[] ToBlob(System.Func<uint, uint> map)
    {
        ByteBuffer b = new ByteBuffer();
        Write(b, map);
        return b.ToArray();
    }
}
