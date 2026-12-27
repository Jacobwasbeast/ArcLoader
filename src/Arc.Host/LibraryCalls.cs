using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class LibraryCalls
{
    private readonly Module _module;
    private readonly Dictionary<uint, string> _names = new Dictionary<uint, string>();

    public LibraryCalls(Module module)
    {
        _module = module;
    }

    public string Find(uint token)
    {
        if (Token.Table(token) == TableId.MethodSpec)
            token = _module.Image.Row(token)[0];
        if (Token.Table(token) != TableId.MemberRef)
            return null;
        if (!_names.TryGetValue(token, out string name))
            _names.Add(token, name = Describe(_module.Image.Row(token)));
        return name;
    }

    private string Describe(uint[] member)
    {
        uint owner = member[0];
        if (Token.Table(owner) == TableId.TypeSpec)
        {
            BlobReader spec = _module.Image.Blob(_module.Image.Row(owner)[0]);
            SigType type = SigType.Read(ref spec);
            if (type.Kind != SigKind.GenericInst)
                return null;
            owner = type.Inner.Token;
        }

        if (Token.Table(owner) != TableId.TypeRef || !IsDotNet(_module.ScopeOf(owner)) || IsDelegate(owner))
            return null;
        BlobReader blob = _module.Image.Blob(member[2]);
        MethodSig signature = MethodSig.Read(ref blob);
        var name = new StringBuilder(_module.TypeName(owner)).Append("::").Append(_module.Image.String(member[1]))
            .Append('(');
        for (int i = 0; i < signature.Params.Length; ++i)
        {
            if (i > 0)
                name.Append(',');
            signature.Params[i].Describe(name, _module);
        }

        return name.Append(')').ToString();
    }

    private bool IsDelegate(uint type)
    {
        string name = _module.TypeName(type).Replace('/', '+') + ", " + _module.ScopeOf(type);
        return Type.GetType(name)?.BaseType == typeof(MulticastDelegate);
    }

    private static bool IsDotNet(string assembly)
    {
        return File.Exists(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), assembly + ".dll"));
    }
}
