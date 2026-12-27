using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace LibrarySelfTest;

internal static class StreamCalls
{
    public static void Run()
    {
        Results.Add("BinaryWriter", () =>
        {
            var stream = new MemoryStream();
            var writer = new BinaryWriter(stream);
            writer.Write(258);
            writer.Write(1.5f);
            writer.Write("hé");
            return Convert.ToHexString(stream.ToArray());
        });
        Results.Add("BinaryReader", () => new BinaryReader(new MemoryStream(new byte[] { 2, 1, 0, 0 })).ReadInt32());
        Results.Add("StreamReader lines",
            () => new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes("a\r\nbé"))).ReadToEnd().Length);
        Results.Add("StringReader and StringWriter", () =>
        {
            var writer = new StringWriter();
            writer.Write(1.5);
            return new StringReader("a\nb").ReadLine() + writer;
        });
        Results.Add("path helpers",
            () => Path.GetFileNameWithoutExtension("a/b.txt") + Path.GetExtension("a/b.txt") +
                Path.GetDirectoryName("a/b.txt") + Path.Combine("a", "b"));
        Results.Add("SHA256", () => Convert.ToHexString(SHA256.HashData(new byte[] { 1, 2, 3 })));
        Results.Add("MD5 and SHA1",
            () => Convert.ToHexString(MD5.HashData(new byte[] { 1 })) +
                Convert.ToHexString(SHA1.HashData(new byte[] { 1 })));
        Results.Add("HMAC", () => Convert.ToHexString(HMACSHA256.HashData(new byte[] { 1 }, new byte[] { 2 })));
    }
}
