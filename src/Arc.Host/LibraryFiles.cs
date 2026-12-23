using System;
using System.IO;
using System.Security.Cryptography;

namespace Arc.Host;

internal static class LibraryFiles
{
    public static StringComparer Names { get; } = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static bool Same(string left, string right)
    {
        if (Names.Equals(left, right))
            return true;
        using var a = File.OpenRead(left);
        using var b = File.OpenRead(right);
        return a.Length == b.Length && SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));
    }
}
