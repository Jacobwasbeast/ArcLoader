using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

public sealed class Importer
{
    private readonly Module _target;
    private readonly Image _image;
    private readonly Dictionary<string, uint> _assemblyRefs = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> _typeRefs = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> _memberRefs = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> _typeSpecs = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> _sigs = new Dictionary<string, uint>();
    private readonly HashSet<string> _aliases = new HashSet<string>();

    public Importer(Module target)
    {
        _target = target;
        _image = target.Image;
        int n = _image.RowCount(TableId.AssemblyRef);
        for (uint i = 1; i <= n; ++i)
        {
            string name = _image.String(_image.Row(TableId.AssemblyRef, i)[6]);
            if (!_assemblyRefs.ContainsKey(name))
                _assemblyRefs[name] = Token.Make(TableId.AssemblyRef, i);
        }

        int t = _image.RowCount(TableId.TypeRef);
        for (uint i = 1; i <= t; ++i)
        {
            uint[] r = _image.Row(TableId.TypeRef, i);
            string key = r[0].ToString("x8") + "|" + _image.String(r[2]) + "|" + _image.String(r[1]);
            if (!_typeRefs.ContainsKey(key))
                _typeRefs[key] = Token.Make(TableId.TypeRef, i);
        }
    }

    public Module Target => _target;

    public void Alias(string assembly)
    {
        _aliases.Add(assembly);
    }

    public bool IsTarget(string assembly)
    {
        return assembly == _target.AssemblyName || _aliases.Contains(assembly);
    }

    public uint AssemblyRef(string name, Module source, uint sourceRef)
    {
        if (_assemblyRefs.TryGetValue(name, out uint found))
            return found;
        uint[] row;
        if (source == null)
            row = new uint[] { 0, 0, 0, 0, 0, 0, _image.AddString(name), 0, 0 };
        else if (Token.Table(sourceRef) == TableId.AssemblyRef)
        {
            uint[] s = source.Image.Row(sourceRef);
            row = new uint[]
            {
                s[0], s[1], s[2], s[3], s[4], _image.AddBlob(source.Image.BlobBytes(s[5])), _image.AddString(name),
                _image.AddString(source.Image.String(s[7])), 0
            };
        }
        else
        {
            uint[] s = source.Image.Row(TableId.Assembly, 1);
            byte[] key = source.Image.BlobBytes(s[6]);
            row = new uint[]
            {
                s[1], s[2], s[3], s[4], 0, _image.AddBlob(key), _image.AddString(name),
                _image.AddString(source.Image.String(s[8])), 0
            };
        }

        uint token = _image.AddRow(TableId.AssemblyRef, row);
        _assemblyRefs[name] = token;
        return token;
    }

    public uint TypeRef(uint scope, string ns, string name)
    {
        string key = scope.ToString("x8") + "|" + ns + "|" + name;
        if (_typeRefs.TryGetValue(key, out uint found))
            return found;
        uint token = _image.AddRow(TableId.TypeRef, new uint[] { scope, _image.AddString(name), _image.AddString(ns) });
        _typeRefs[key] = token;
        return token;
    }

    public uint ExternalType(string assembly, string fullName)
    {
        if (IsTarget(assembly))
        {
            TypeInfo local = _target.FindType(fullName);
            if (local == null)
                throw new WeaveException("type " + fullName + " is not in " + _target.AssemblyName);
            return local.Token;
        }

        uint scope = AssemblyRef(assembly, null, 0);
        return TypeRefByName(scope, fullName);
    }

    private uint TypeRefByName(uint scope, string fullName)
    {
        int slash = fullName.LastIndexOf('/');
        if (slash >= 0)
        {
            uint outer = TypeRefByName(scope, fullName.Substring(0, slash));
            return TypeRef(outer, "", fullName.Substring(slash + 1));
        }

        int dot = fullName.LastIndexOf('.');
        string ns = dot >= 0 ? fullName.Substring(0, dot) : "";
        string name = dot >= 0 ? fullName.Substring(dot + 1) : fullName;
        return TypeRef(scope, ns, name);
    }

    public uint ImportType(Module source, uint token)
    {
        TableId t = Token.Table(token);
        if (t == TableId.TypeSpec)
        {
            BlobReader r = source.Image.Blob(source.Image.Row(token)[0]);
            SigType spec = SigType.Read(ref r);
            ByteBuffer b = new ByteBuffer();
            spec.Write(b, x => ImportType(source, x));
            return TypeSpec(b.ToArray());
        }

        string scope = source.ScopeOf(token);
        string name = source.TypeName(token);
        if (IsTarget(scope))
        {
            TypeInfo def = _target.FindType(name);
            if (def == null)
                throw new WeaveException("type " + name + " is not in " + _target.AssemblyName);
            return def.Token;
        }

        uint asmRef;
        if (t == TableId.TypeDef)
            asmRef = AssemblyRef(scope, source, Token.Make(TableId.Assembly, 1));
        else
        {
            uint root = token;
            while (Token.Table(source.Image.Row(root)[0]) == TableId.TypeRef)
                root = source.Image.Row(root)[0];
            asmRef = AssemblyRef(scope, source, source.Image.Row(root)[0]);
        }

        return TypeRefByName(asmRef, name);
    }

    public uint TypeSpec(SigType type)
    {
        ByteBuffer b = new ByteBuffer();
        type.Write(b, x => x);
        return TypeSpec(b.ToArray());
    }

    private uint TypeSpec(byte[] blob)
    {
        string key = System.Convert.ToBase64String(blob);
        if (!_typeSpecs.TryGetValue(key, out uint token))
        {
            token = _image.AddRow(TableId.TypeSpec, new uint[] { _image.AddBlob(blob) });
            _typeSpecs[key] = token;
        }

        return token;
    }

    public SigType ImportSig(Module source, SigType t)
    {
        ByteBuffer b = new ByteBuffer();
        t.Write(b, x => ImportType(source, x));
        byte[] blob = b.ToArray();
        BlobReader r = new BlobReader(blob, 0, blob.Length);
        return SigType.Read(ref r);
    }

    public uint MemberRef(uint parent, string name, byte[] signature)
    {
        string key = parent.ToString("x8") + "|" + name + "|" + System.Convert.ToBase64String(signature);
        if (_memberRefs.TryGetValue(key, out uint found))
            return found;
        uint token = _image.AddRow(TableId.MemberRef,
            new uint[] { parent, _image.AddString(name), _image.AddBlob(signature) });
        _memberRefs[key] = token;
        return token;
    }

    public uint ImportMethod(Module source, uint methodRow)
    {
        TypeInfo owner = source.Types[(int)source.MethodOwner(methodRow) - 1];
        uint parent = ImportType(source, owner.Token);
        MethodSig sig = source.MethodSignature(methodRow);
        string name = source.MethodName(methodRow);
        byte[] blob = sig.ToBlob(x => ImportType(source, x));
        if (Token.Table(parent) == TableId.TypeDef)
            return LocalMethod(parent, name, blob);
        return MemberRef(parent, name, blob);
    }

    public uint LocalMethod(uint typeDef, string name, byte[] blob)
    {
        TypeInfo type = _target.TypeOf(typeDef);
        for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
            if (_target.MethodName(row) == name && Bytes.Same(_target.MethodSignature(row).ToBlob(x => x), blob))
                return Token.Make(TableId.MethodDef, row);
        throw new WeaveException("method " + name + " is not on " + type.FullName + " in " + _target.AssemblyName);
    }

    public uint LocalField(uint typeDef, string name)
    {
        TypeInfo type = _target.TypeOf(typeDef);
        for (uint row = type.FieldStart; row < type.FieldEnd; ++row)
            if (_target.FieldName(row) == name)
                return Token.Make(TableId.Field, row);
        throw new WeaveException("field " + name + " is not on " + type.FullName + " in " + _target.AssemblyName);
    }

    public uint StandAloneSig(byte[] blob)
    {
        string key = System.Convert.ToBase64String(blob);
        if (_sigs.TryGetValue(key, out uint found))
            return found;
        uint token = _image.AddRow(TableId.StandAloneSig, new uint[] { _image.AddBlob(blob) });
        _sigs[key] = token;
        return token;
    }
}
