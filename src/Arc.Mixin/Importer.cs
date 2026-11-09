using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

public sealed class Importer
{
    private readonly Module mTarget;
    private readonly Image mImage;
    private readonly Dictionary<string, uint> mAssemblyRefs = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> mTypeRefs = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> mMemberRefs = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> mTypeSpecs = new Dictionary<string, uint>();
    private readonly Dictionary<string, uint> mSigs = new Dictionary<string, uint>();
    private readonly HashSet<string> mAliases = new HashSet<string>();

    public Importer(Module target)
    {
        mTarget = target;
        mImage = target.Image;
        int n = mImage.RowCount(TableId.AssemblyRef);
        for (uint i = 1; i <= n; ++i)
        {
            string name = mImage.String(mImage.Row(TableId.AssemblyRef, i)[6]);
            if (!mAssemblyRefs.ContainsKey(name))
                mAssemblyRefs[name] = Token.Make(TableId.AssemblyRef, i);
        }
        int t = mImage.RowCount(TableId.TypeRef);
        for (uint i = 1; i <= t; ++i)
        {
            uint[] r = mImage.Row(TableId.TypeRef, i);
            string key = r[0].ToString("x8") + "|" + mImage.String(r[2]) + "|" + mImage.String(r[1]);
            if (!mTypeRefs.ContainsKey(key))
                mTypeRefs[key] = Token.Make(TableId.TypeRef, i);
        }
    }

    public Module Target => mTarget;

    public void Alias(string assembly)
    {
        mAliases.Add(assembly);
    }

    public bool IsTarget(string assembly)
    {
        return assembly == mTarget.AssemblyName || mAliases.Contains(assembly);
    }

    public uint AssemblyRef(string name, Module source, uint sourceRef)
    {
        if (mAssemblyRefs.TryGetValue(name, out uint found))
            return found;
        uint[] row;
        if (source == null)
            row = new uint[] { 0, 0, 0, 0, 0, 0, mImage.AddString(name), 0, 0 };
        else if (Token.Table(sourceRef) == TableId.AssemblyRef)
        {
            uint[] s = source.Image.Row(sourceRef);
            row = new uint[] { s[0], s[1], s[2], s[3], s[4], mImage.AddBlob(source.Image.BlobBytes(s[5])), mImage.AddString(name),
                               mImage.AddString(source.Image.String(s[7])), 0 };
        }
        else
        {
            uint[] s = source.Image.Row(TableId.Assembly, 1);
            byte[] key = source.Image.BlobBytes(s[6]);
            row = new uint[] { s[1], s[2], s[3], s[4], 0, mImage.AddBlob(key), mImage.AddString(name),
                               mImage.AddString(source.Image.String(s[8])), 0 };
        }
        uint token = mImage.AddRow(TableId.AssemblyRef, row);
        mAssemblyRefs[name] = token;
        return token;
    }

    public uint TypeRef(uint scope, string ns, string name)
    {
        string key = scope.ToString("x8") + "|" + ns + "|" + name;
        if (mTypeRefs.TryGetValue(key, out uint found))
            return found;
        uint token = mImage.AddRow(TableId.TypeRef, new uint[] { scope, mImage.AddString(name), mImage.AddString(ns) });
        mTypeRefs[key] = token;
        return token;
    }

    public uint ExternalType(string assembly, string fullName)
    {
        if (IsTarget(assembly))
        {
            TypeInfo local = mTarget.FindType(fullName);
            if (local == null)
                throw new WeaveException("type " + fullName + " is not in " + mTarget.AssemblyName);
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
            byte[] blob = b.ToArray();
            string key = System.Convert.ToBase64String(blob);
            if (mTypeSpecs.TryGetValue(key, out uint found))
                return found;
            uint added = mImage.AddRow(TableId.TypeSpec, new uint[] { mImage.AddBlob(blob) });
            mTypeSpecs[key] = added;
            return added;
        }
        string scope = source.ScopeOf(token);
        string name = source.TypeName(token);
        if (IsTarget(scope))
        {
            TypeInfo def = mTarget.FindType(name);
            if (def == null)
                throw new WeaveException("type " + name + " is not in " + mTarget.AssemblyName);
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
        if (mMemberRefs.TryGetValue(key, out uint found))
            return found;
        uint token = mImage.AddRow(TableId.MemberRef, new uint[] { parent, mImage.AddString(name), mImage.AddBlob(signature) });
        mMemberRefs[key] = token;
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
        TypeInfo type = mTarget.TypeOf(typeDef);
        for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
            if (mTarget.MethodName(row) == name && Bytes.Same(mTarget.MethodSignature(row).ToBlob(x => x), blob))
                return Token.Make(TableId.MethodDef, row);
        throw new WeaveException("method " + name + " is not on " + type.FullName + " in " + mTarget.AssemblyName);
    }

    public uint LocalField(uint typeDef, string name)
    {
        TypeInfo type = mTarget.TypeOf(typeDef);
        for (uint row = type.FieldStart; row < type.FieldEnd; ++row)
            if (mTarget.FieldName(row) == name)
                return Token.Make(TableId.Field, row);
        throw new WeaveException("field " + name + " is not on " + type.FullName + " in " + mTarget.AssemblyName);
    }

    public uint StandAloneSig(byte[] blob)
    {
        string key = System.Convert.ToBase64String(blob);
        if (mSigs.TryGetValue(key, out uint found))
            return found;
        uint token = mImage.AddRow(TableId.StandAloneSig, new uint[] { mImage.AddBlob(blob) });
        mSigs[key] = token;
        return token;
    }
}
