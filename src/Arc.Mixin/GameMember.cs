using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class GameMember
{
    public string Owner { get; private set; }
    public string OwnerType { get; private set; }
    public string Name { get; private set; }
    public MethodSig Method { get; private set; }
    public SigType Field { get; private set; }
    public SigType[] TypeArgs { get; private set; }
    public SigType[] MethodArgs { get; private set; }

    public static GameMember Read(Module game, uint token)
    {
        Image image = game.Image;
        GameMember member = new GameMember();
        if (Token.Table(token) == TableId.MethodSpec)
        {
            uint[] spec = image.Row(token);
            member.MethodArgs = ReadMethodArgs(image, spec[1]);
            token = spec[0];
        }

        uint row = Token.Row(token);
        switch (Token.Table(token))
        {
            case TableId.MethodDef:
                member.SetOwner(game.Types[(int)game.MethodOwner(row) - 1].FullName);
                member.Name = game.MethodName(row);
                member.Method = game.MethodSignature(row);
                return member;
            case TableId.Field:
                member.SetOwner(game.Types[(int)game.FieldOwner(row) - 1].FullName);
                member.Name = game.FieldName(row);
                member.Field = game.FieldType(row);
                return member;
            case TableId.MemberRef:
                member.ReadReference(game, image.Row(token));
                return member;
            default:
                throw new WeaveException("unexpected member operand");
        }
    }

    public SigType Resolve(SigType type)
    {
        return type.Substitute(TypeArgs, MethodArgs);
    }

    private void SetOwner(string name)
    {
        Owner = name;
        OwnerType = name;
    }

    private void ReadReference(Module game, uint[] row)
    {
        Image image = game.Image;
        SetOwner(game.TypeName(row[0]));
        if (Token.Table(row[0]) == TableId.TypeSpec)
        {
            BlobReader owner = image.Blob(image.Row(row[0])[0]);
            SigType type = SigType.Read(ref owner);
            if (type.Kind == SigKind.GenericInst)
            {
                Owner = game.TypeName(type.Inner.Token);
                TypeArgs = type.Args;
            }
        }

        Name = image.String(row[1]);
        BlobReader signature = image.Blob(row[2]);
        if (signature.Peek() != 0x06)
        {
            Method = MethodSig.Read(ref signature);
            return;
        }

        signature.Byte();
        Field = SigType.Read(ref signature);
    }

    private static SigType[] ReadMethodArgs(Image image, uint blob)
    {
        BlobReader reader = image.Blob(blob);
        if (reader.Byte() != 0x0A)
            throw new MetadataException(image.Name + ": bad generic method signature");
        SigType[] args = new SigType[reader.Compressed()];
        for (int i = 0; i < args.Length; ++i)
            args[i] = SigType.Read(ref reader);
        return args;
    }
}
