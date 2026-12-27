using System;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace LibrarySelfTest;

internal static class ByteOrderCalls
{
    private const string LongText = "The quick brown fox jumps over the lazy dog, zażółć gęślą jaźń 漢字 😀 0123456789";

    public static void Run()
    {
        Results.Add("parse eight digits", () => Double("12345678") + Double("1234.5678"));
        Results.Add("parse nine digits", () => Double("0.166666667") + Double("123456789"));
        Results.Add("parse long fraction", () => Double("3.14159265358979323846264338327950288"));
        Results.Add("parse float", () => float.Parse("0.123456789", CultureInfo.InvariantCulture));
        Results.Add("parse small exponent", () => Double("1.2345678901234567e-300"));
        Results.Add("parse long integer", () => long.Parse("9123456789012345678") + int.Parse("-12345678"));
        Results.Add("parse UTF8", () => double.Parse("98765.4321"u8, CultureInfo.InvariantCulture));
        Results.Add("print long numbers", () => 9123456789012345678L.ToString() + 12345678 + 0.1234567890123);
        Results.Add("hex text", () => Convert.ToHexString(Bytes(40)) + Convert.ToHexStringLower(Bytes(9)));
        Results.Add("hex parse",
            () => Sum(Convert.FromHexString("000102030405060708090A0B0C0D0E0F101112131415161718")));
        Results.Add("hex numbers", () => 0x1234ABCD.ToString("X8") + uint.Parse("89ABCDEF", NumberStyles.HexNumber));
        Results.Add("binary number", () => 0b1011001.ToString("B12") + byte.Parse("1010", NumberStyles.BinaryNumber));
        Results.Add("Base64 long", () => Convert.ToBase64String(Bytes(50)));
        Results.Add("Base64 parse long", () => Sum(Convert.FromBase64String(Convert.ToBase64String(Bytes(50)))));
        Results.Add("Base64 url", () => Base64Url.EncodeToString(Bytes(31)));
        Results.Add("Base64 url parse", () => Sum(Base64Url.DecodeFromChars(Base64Url.EncodeToString(Bytes(31)))));
        Results.Add("Base64 UTF8", () =>
        {
            var text = new byte[64];
            Base64Url.EncodeToUtf8(Bytes(31), text, out _, out int written);
            Base64.EncodeToUtf8(Bytes(13), text.AsSpan(written), out _, out int more);
            return Encoding.ASCII.GetString(text, 0, written + more);
        });
        Results.Add("UTF8 long", () => Sum(Encoding.UTF8.GetBytes(LongText)));
        Results.Add("UTF8 long read", () => Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(LongText)) == LongText);
        Results.Add("UTF16 long", () => Sum(Encoding.Unicode.GetBytes(LongText)));
        Results.Add("UTF16 long read", () => Encoding.Unicode.GetString(Encoding.Unicode.GetBytes(LongText)));
        Results.Add("UTF16 big long", () => Sum(Encoding.BigEndianUnicode.GetBytes(LongText)));
        Results.Add("UTF32", () => Convert.ToHexString(Encoding.UTF32.GetBytes("a😀")));
        Results.Add("case of long text", () => LongText.ToUpperInvariant() + LongText.ToLowerInvariant());
        Results.Add("compare long text",
            () => string.Equals(LongText, LongText.ToUpperInvariant(), StringComparison.OrdinalIgnoreCase) + "" +
                Math.Sign(string.CompareOrdinal(LongText, LongText + "a")) + LongText.IndexOf("9", 3));
        Results.Add("BitArray from bytes", () => Bits(new BitArray(Bytes(6))));
        Results.Add("BitArray to bytes", () =>
        {
            var bytes = new byte[6];
            new BitArray(Bytes(6)).Not().CopyTo(bytes, 0);
            return Convert.ToHexString(bytes);
        });
        Results.Add("BitArray to numbers", () =>
        {
            var numbers = new int[2];
            new BitArray(Bytes(6)).CopyTo(numbers, 0);
            return numbers[0] + " " + numbers[1];
        });
        Results.Add("BitArray to flags", () =>
        {
            var flags = new bool[50];
            new BitArray(Bytes(6)).CopyTo(flags, 2);
            return flags[1] + " " + flags[2] + " " + flags[49];
        });
        Results.Add("BitArray from numbers", () => Bits(new BitArray(new[] { 1, 256 })));
        Results.Add("BitArray shift", () => Bits(new BitArray(Bytes(6)).LeftShift(3)));
        Results.Add("BigInteger bytes",
            () => Convert.ToHexString(BigInteger.Parse("123456789012345678901").ToByteArray()));
        Results.Add("BigInteger big bytes",
            () => Convert.ToHexString(BigInteger.Parse("-123456789012345678901").ToByteArray(false, true)));
        Results.Add("BigInteger from bytes", () => new BigInteger(Bytes(13)));
        Results.Add("BigInteger from big bytes", () => new BigInteger(Bytes(13), true, true));
        Results.Add("BigInteger long text",
            () => BigInteger.Parse("98765432109876543210987654321098765432109876543210"));
        Results.Add("BigInteger divide", () => BigInteger.Pow(7, 60) / BigInteger.Pow(3, 40) % 1000000007);
        Results.Add("Int128", () => Int128.Parse("123456789012345678901234567890") * 3 / 7);
        Results.Add("UInt128 bytes", () =>
        {
            var bytes = new byte[16];
            BinaryPrimitives.WriteUInt128LittleEndian(bytes, UInt128.Parse("123456789012345678901234567890"));
            return Convert.ToHexString(bytes) + BinaryPrimitives.ReadUInt128BigEndian(bytes);
        });
        Results.Add("generic big bytes",
            () => ReadBig<int>(Bytes(4)) + ReadBig<long>(Bytes(8)) + ReadBig<ushort>(Bytes(2)));
        Results.Add("generic little bytes", () => ReadLittle<int>(Bytes(4)) + ReadLittle<long>(Bytes(8)));
        Results.Add("generic short bytes",
            () => Short<short>([1, 2]) + Short<ushort>([1, 2]) + Short<char>([65, 1]) + Short<short>([254, 255]) +
                Short<ushort>([200]) + Short<short>([200]) + Short<ushort>([1, 2, 0]) + Short<ushort>([1, 2, 3]) +
                Short<short>([]));
        Results.Add("constant numbers", () =>
        {
            ReadOnlySpan<int> numbers = [1, 256, 65536, -2];
            ReadOnlySpan<double> fractions = [1.5, -2.25];
            return numbers[1] + numbers[2] + numbers[3] + fractions[0] + fractions[1];
        });
        Results.Add("constant characters", () =>
        {
            ReadOnlySpan<char> letters = ['a', '漢', 'z'];
            return letters.ToString();
        });
        Results.Add("reverse numbers", () =>
        {
            var numbers = new[] { 1, 2, 3 };
            BinaryPrimitives.ReverseEndianness(numbers, numbers);
            return numbers[0] + " " + BinaryPrimitives.ReverseEndianness((short)258);
        });
    }

    private static double Double(string text)
    {
        return double.Parse(text, CultureInfo.InvariantCulture);
    }

    private static byte[] Bytes(int count)
    {
        var bytes = new byte[count];
        for (int i = 0; i < count; ++i)
            bytes[i] = (byte)(i * 37 + 11);
        return bytes;
    }

    private static string Sum(byte[] bytes)
    {
        uint sum = 0;
        foreach (byte value in bytes)
            sum = sum * 31 + value;
        return bytes.Length + " " + sum;
    }

    private static string Bits(BitArray bits)
    {
        var text = new StringBuilder();
        foreach (bool bit in bits)
            text.Append(bit ? '1' : '0');
        return text.ToString();
    }

    private static string Short<T>(byte[] bytes) where T : IBinaryInteger<T>
    {
        string little = T.TryReadLittleEndian(bytes, false, out T value) ? Wide(value) : "no";
        string big = T.TryReadBigEndian(bytes, false, out value) ? Wide(value) : "no";
        return little + "/" + big + " ";
    }

    private static string Wide<T>(T value) where T : IBinaryInteger<T>
    {
        return long.CreateTruncating(value).ToString();
    }

    private static T ReadBig<T>(byte[] bytes) where T : IBinaryInteger<T>
    {
        return T.ReadBigEndian(bytes, false);
    }

    private static T ReadLittle<T>(byte[] bytes) where T : IBinaryInteger<T>
    {
        return T.ReadLittleEndian(bytes, false);
    }
}
