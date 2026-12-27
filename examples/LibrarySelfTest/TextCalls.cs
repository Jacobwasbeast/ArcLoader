using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LibrarySelfTest;

internal static class TextCalls
{
    public static void Run()
    {
        Results.Add("format numbers",
            () => string.Format(CultureInfo.InvariantCulture, "{0:N2} {1:D3} {2:P0} {3:X4} {4:E2}", 1234.5, 7, 0.5,
                255, 12345.678));
        Results.Add("format shortest float",
            () => 0.1f.ToString(CultureInfo.InvariantCulture) + " " + 0.1 + " " + 1e21 + " " + (1.0 / 3) + " " +
                float.MaxValue);
        Results.Add("interpolation", () => $"{5,4}|{-5,-4}|{1.5:0.00}|{true}");
        Results.Add("parse numbers",
            () => double.Parse("-1.25e3", CultureInfo.InvariantCulture) + int.Parse("ff", NumberStyles.HexNumber) +
                long.Parse("-9223372036854775808"));
        Results.Add("try parse failure", () => int.TryParse("12x", out int value) + value.ToString());
        Results.Add("split and join",
            () => string.Join("|",
                " a, b ,,c ".Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
        Results.Add("replace and pad",
            () => "banana".Replace("an", "AN").PadLeft(8, '.').PadRight(9, '-').Insert(1, "x").Remove(2, 1));
        Results.Add("search",
            () => "hello world".IndexOf("wor", StringComparison.Ordinal) + "hello".LastIndexOf('l') +
                "a.b,c".IndexOfAny(new[] { ',', ';' }));
        Results.Add("compare ignoring case",
            () => "HeLLo".Equals("hEllO", StringComparison.OrdinalIgnoreCase) + "" +
                string.Compare("a", "B", StringComparison.OrdinalIgnoreCase));
        Results.Add("order of culture compare",
            () => Math.Sign(string.Compare("a", "B", StringComparison.InvariantCulture)));
        Results.Add("upper and lower", () => "straße éa".ToUpperInvariant() + "ÀB".ToLowerInvariant());
        Results.Add("char categories",
            () => char.IsLetter('é') + "" + char.IsDigit('5') + char.IsWhiteSpace('\u00a0') + char.IsPunctuation('!') +
                char.IsUpper('Ä') + char.GetUnicodeCategory('+'));
        Results.Add("StringBuilder",
            () => new StringBuilder("abc").Append(1.5).Append(true).Insert(0, 7).Replace("b", "BB")
                .AppendJoin(",", 1, 2).AppendFormat("{0:00}", 3).ToString());
        Results.Add("UTF8 round trip",
            () => Encoding.UTF8.GetString(Encoding.UTF8.GetBytes("aé漢😀")) +
                Convert.ToHexString(Encoding.UTF8.GetBytes("é漢😀")));
        Results.Add("UTF16 bytes",
            () => Convert.ToHexString(Encoding.Unicode.GetBytes("aé")) +
                Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes("aé")));
        Results.Add("Latin1 and ASCII",
            () => Convert.ToHexString(Encoding.Latin1.GetBytes("é")) +
                Encoding.ASCII.GetString(new byte[] { 65, 200 }));
        Results.Add("Base64",
            () => Convert.ToBase64String(new byte[] { 1, 2, 3, 250 }) + Convert.FromBase64String("AQID").Length);
        Results.Add("runes", () => new List<Rune>("a😀".EnumerateRunes()).Count + char.ConvertFromUtf32(0x1F600));
        Results.Add("string comparer dictionary",
            () => new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["Key"] = 3 }["KEY"]);
        Results.Add("span parsing", () => int.Parse("x42y".AsSpan(1, 2)) + "a b".AsSpan().Trim().Length);
        Results.Add("string create", () => string.Create(3, 5, (text, count) => text.Fill((char)('a' + count))));
        Results.Add("text elements", () => new StringInfo("e\u0301a").LengthInTextElements);
        Results.Add("Guid parse",
            () => Guid.ParseExact("00112233445566778899aabbccddeeff", "N").ToString() +
                Guid.Parse("{00112233-4455-6677-8899-aabbccddeeff}"));
        Results.Add("Guid from bytes",
            () => new Guid(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 }).ToString());
        Results.Add("Guid from numbers",
            () => Convert.ToHexString(new Guid(0x01020304, 0x0506, 0x0708, 9, 10, 11, 12, 13, 14, 15, 16)
                .ToByteArray()));
        Results.Add("Guid write bytes", () =>
        {
            var bytes = new byte[16];
            Guid.Parse("00112233-4455-6677-8899-aabbccddeeff").TryWriteBytes(bytes);
            return Convert.ToHexString(bytes);
        });
        Results.Add("Guid text", () => new Guid("00112233-4455-6677-8899-aabbccddeeff").ToString("N"));
        Results.Add("Guid bytes",
            () => Convert.ToHexString(new Guid("00112233-4455-6677-8899-aabbccddeeff").ToByteArray()));
        Results.Add("Guid bytes big endian",
            () => Convert.ToHexString(new Guid("00112233-4455-6677-8899-aabbccddeeff").ToByteArray(true)));
        Results.Add("Version", () => new Version("1.10").CompareTo(new Version("1.9")));
    }
}
