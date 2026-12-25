using System;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class MissingLibraries
{
    private const string Cryptography = "System.Security.Cryptography.";

    private static readonly string[] s_hashes = { "MD5", "SHA1", "SHA256", "SHA384", "SHA512", "HMAC", "Hash", "IncrementalHash" };

    private readonly Module _module;

    public MissingLibraries(Module module)
    {
        _module = module;
    }

    public string Find(uint token)
    {
        if (Token.Table(token) == TableId.MethodSpec)
            token = _module.Image.Row(token)[0];
        if (Token.Table(token) != TableId.MemberRef)
            return null;
        uint owner = _module.Image.Row(token)[0];
        if (Token.Table(owner) is not (TableId.TypeRef or TableId.TypeSpec))
            return null;
        string type = _module.TypeName(owner);
        return type.StartsWith(Cryptography, StringComparison.Ordinal) &&
               !Array.Exists(s_hashes, name => type.AsSpan(Cryptography.Length).StartsWith(name, StringComparison.Ordinal))
            ? type + "." + _module.Image.String(_module.Image.Row(token)[1])
            : null;
    }
}
