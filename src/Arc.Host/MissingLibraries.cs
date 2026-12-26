using System;

namespace Arc.Host;

internal sealed class MissingLibraries
{
    private const string Cryptography = "System.Security.Cryptography.";

    private static readonly string[] s_hashes = { "MD5", "SHA1", "SHA256", "SHA384", "SHA512", "HMAC", "Hash", "IncrementalHash" };

    private readonly ModCalls _calls;

    public MissingLibraries(ModCalls calls)
    {
        _calls = calls;
    }

    public string Find(uint token)
    {
        return _calls.TryGetExternal(token, out string type, out string method) &&
               type.StartsWith(Cryptography, StringComparison.Ordinal) &&
               !Array.Exists(s_hashes, name => type.AsSpan(Cryptography.Length).StartsWith(name, StringComparison.Ordinal))
            ? type + "." + method
            : null;
    }
}
