using System.Collections.Generic;

namespace Arc.Metadata;

public static class LocalSig
{
    public static List<SigType> Read(Image image, uint token)
    {
        List<SigType> locals = new List<SigType>();
        if (Token.IsNil(token))
            return locals;
        BlobReader r = image.Blob(image.Row(token)[0]);
        if (r.Byte() != 0x07)
            throw new MetadataException(image.Name + ": bad local signature");
        uint n = r.Compressed();
        for (uint i = 0; i < n; ++i)
            locals.Add(SigType.Read(ref r));
        return locals;
    }

    public static byte[] Write(List<SigType> locals, System.Func<uint, uint> map)
    {
        ByteBuffer b = new ByteBuffer();
        b.U8(0x07);
        b.Compressed((uint)locals.Count);
        for (int i = 0; i < locals.Count; ++i)
            locals[i].Write(b, map);
        return b.ToArray();
    }
}
