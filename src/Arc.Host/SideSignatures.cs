using Arc.Metadata;

namespace Arc.Host;

internal sealed class SideSignatures
{
    private const byte GenericMethodInstantiation = 0x0A;
    private readonly string _absent;

    public SideSignatures(string absent)
    {
        _absent = absent;
    }

    public string MissingType(Module module, uint token)
    {
        if (Token.Table(token) == TableId.MethodSpec)
        {
            uint[] method = module.Image.Row(token);
            BlobReader args = module.Image.Blob(method[1]);
            if (args.Byte() != GenericMethodInstantiation)
                throw new MetadataException("Invalid generic method signature");
            uint count = args.Compressed();
            for (uint i = 0; i < count; ++i)
            {
                string missing = MissingType(module, SigType.Read(ref args));
                if (missing != null)
                    return missing;
            }

            token = method[0];
        }

        if (Token.Table(token) == TableId.MemberRef)
        {
            uint[] member = module.Image.Row(token);
            string owner = MissingType(module, member[0]);
            if (owner != null)
                return owner;
            BlobReader reference = module.Image.Blob(member[2]);
            string missing = MissingSignature(module, ref reference);
            return missing == null ? null : missing + " in the signature of " + module.Image.String(member[1]);
        }
        if (Token.Table(token) == TableId.Field)
            return MissingType(module, module.FieldType(Token.Row(token)));
        if (Token.Table(token) == TableId.MethodDef)
            return MissingType(module, module.MethodSignature(Token.Row(token)));
        if (Token.Table(token) == TableId.TypeRef && module.ScopeOf(token) == _absent)
            return module.TypeName(token);
        if (Token.Table(token) != TableId.TypeSpec)
            return null;
        BlobReader signature = module.Image.Blob(module.Image.Row(token)[0]);
        return MissingType(module, SigType.Read(ref signature));
    }

    private string MissingSignature(Module module, ref BlobReader signature)
    {
        if (signature.Peek() != (byte)System.Reflection.Metadata.SignatureKind.Field)
            return MissingType(module, MethodSig.Read(ref signature));
        signature.Byte();
        return MissingType(module, SigType.Read(ref signature));
    }

    private string MissingType(Module module, MethodSig method)
    {
        string missing = MissingType(module, method.Return);
        if (missing != null)
            return missing;
        foreach (SigType parameter in method.Params)
        {
            missing = MissingType(module, parameter);
            if (missing != null)
                return missing;
        }
        return null;
    }

    private string MissingType(Module module, SigType type)
    {
        if (type.Kind is SigKind.Class or SigKind.ValueType)
            return MissingType(module, type.Token);
        string missing = type.Inner == null ? null : MissingType(module, type.Inner);
        if (missing == null && type.Args != null)
            foreach (SigType arg in type.Args)
            {
                missing = MissingType(module, arg);
                if (missing != null)
                    break;
            }

        return missing;
    }
}
