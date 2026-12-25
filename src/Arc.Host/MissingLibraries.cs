using System;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class MissingLibraries
{
    private static readonly string[] s_types =
    {
        "System.Security.Cryptography.", "System.Threading.Tasks.", "System.Threading.ThreadPool",
        "System.Threading.Timer"
    };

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
        return Array.Exists(s_types, name => type.StartsWith(name, StringComparison.Ordinal))
            ? type + "." + _module.Image.String(_module.Image.Row(token)[1])
            : null;
    }
}
