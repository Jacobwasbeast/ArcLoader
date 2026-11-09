namespace Arc.Metadata;

public static class Schema
{
    public const int TableCount = 0x2D;
    public const int CodedCount = 13;

    public const byte U2 = 1, U4 = 2, Str = 3, Guid = 4, Blob = 5;
    public const byte Index = 0x40, CodedFlag = 0x80;

    private static byte I(TableId t) => (byte)(Index | (byte)t);
    private static byte C(Coded c) => (byte)(CodedFlag | (byte)c);

    public static readonly byte[][] Columns =
    {
        new byte[] { U2, Str, Guid, Guid, Guid },
        new byte[] { C(Coded.ResolutionScope), Str, Str },
        new byte[] { U4, Str, Str, C(Coded.TypeDefOrRef), I(TableId.Field), I(TableId.MethodDef) },
        new byte[] { I(TableId.Field) },
        new byte[] { U2, Str, Blob },
        new byte[] { I(TableId.MethodDef) },
        new byte[] { U4, U2, U2, Str, Blob, I(TableId.Param) },
        new byte[] { I(TableId.Param) },
        new byte[] { U2, U2, Str },
        new byte[] { I(TableId.TypeDef), C(Coded.TypeDefOrRef) },
        new byte[] { C(Coded.MemberRefParent), Str, Blob },
        new byte[] { U2, C(Coded.HasConstant), Blob },
        new byte[] { C(Coded.HasCustomAttribute), C(Coded.CustomAttributeType), Blob },
        new byte[] { C(Coded.HasFieldMarshal), Blob },
        new byte[] { U2, C(Coded.HasDeclSecurity), Blob },
        new byte[] { U2, U4, I(TableId.TypeDef) },
        new byte[] { U4, I(TableId.Field) },
        new byte[] { Blob },
        new byte[] { I(TableId.TypeDef), I(TableId.Event) },
        new byte[] { I(TableId.Event) },
        new byte[] { U2, Str, C(Coded.TypeDefOrRef) },
        new byte[] { I(TableId.TypeDef), I(TableId.Property) },
        new byte[] { I(TableId.Property) },
        new byte[] { U2, Str, Blob },
        new byte[] { U2, I(TableId.MethodDef), C(Coded.HasSemantics) },
        new byte[] { I(TableId.TypeDef), C(Coded.MethodDefOrRef), C(Coded.MethodDefOrRef) },
        new byte[] { Str },
        new byte[] { Blob },
        new byte[] { U2, C(Coded.MemberForwarded), Str, I(TableId.ModuleRef) },
        new byte[] { U4, I(TableId.Field) },
        new byte[] { U4, U4 },
        new byte[] { U4 },
        new byte[] { U4, U2, U2, U2, U2, U4, Blob, Str, Str },
        new byte[] { U4 },
        new byte[] { U4, U4, U4 },
        new byte[] { U2, U2, U2, U2, U4, Blob, Str, Str, Blob },
        new byte[] { U4, I(TableId.AssemblyRef) },
        new byte[] { U4, U4, U4, I(TableId.AssemblyRef) },
        new byte[] { U4, Str, Blob },
        new byte[] { U4, U4, Str, Str, C(Coded.Implementation) },
        new byte[] { U4, U4, Str, C(Coded.Implementation) },
        new byte[] { I(TableId.TypeDef), I(TableId.TypeDef) },
        new byte[] { U2, U2, C(Coded.TypeOrMethodDef), Str },
        new byte[] { C(Coded.MethodDefOrRef), Blob },
        new byte[] { I(TableId.GenericParam), C(Coded.TypeDefOrRef) },
    };

    private const byte None = 0xFF;
    private const byte Unused = 0xFE;

    public static readonly byte[][] CodedTables =
    {
        new byte[] { (byte)TableId.TypeDef, (byte)TableId.TypeRef, (byte)TableId.TypeSpec },
        new byte[] { (byte)TableId.Field, (byte)TableId.Param, (byte)TableId.Property },
        new byte[] { (byte)TableId.MethodDef, (byte)TableId.Field, (byte)TableId.TypeRef, (byte)TableId.TypeDef, (byte)TableId.Param,
                     (byte)TableId.InterfaceImpl, (byte)TableId.MemberRef, (byte)TableId.Module, (byte)TableId.DeclSecurity,
                     (byte)TableId.Property, (byte)TableId.Event, (byte)TableId.StandAloneSig, (byte)TableId.ModuleRef,
                     (byte)TableId.TypeSpec, (byte)TableId.Assembly, (byte)TableId.AssemblyRef, (byte)TableId.File,
                     (byte)TableId.ExportedType, (byte)TableId.ManifestResource, (byte)TableId.GenericParam,
                     (byte)TableId.GenericParamConstraint, (byte)TableId.MethodSpec },
        new byte[] { (byte)TableId.Field, (byte)TableId.Param },
        new byte[] { (byte)TableId.TypeDef, (byte)TableId.MethodDef, (byte)TableId.Assembly },
        new byte[] { (byte)TableId.TypeDef, (byte)TableId.TypeRef, (byte)TableId.ModuleRef, (byte)TableId.MethodDef, (byte)TableId.TypeSpec },
        new byte[] { (byte)TableId.Event, (byte)TableId.Property },
        new byte[] { (byte)TableId.MethodDef, (byte)TableId.MemberRef },
        new byte[] { (byte)TableId.Field, (byte)TableId.MethodDef },
        new byte[] { (byte)TableId.File, (byte)TableId.AssemblyRef, (byte)TableId.ExportedType },
        new byte[] { Unused, Unused, (byte)TableId.MethodDef, (byte)TableId.MemberRef, Unused },
        new byte[] { (byte)TableId.Module, (byte)TableId.ModuleRef, (byte)TableId.AssemblyRef, (byte)TableId.TypeRef },
        new byte[] { (byte)TableId.TypeDef, (byte)TableId.MethodDef },
    };

    public static readonly byte[] CodedBits = { 2, 2, 5, 1, 2, 3, 1, 1, 1, 2, 3, 2, 1 };

    public static bool IsUnused(byte table) => table == Unused || table == None;

    public static uint Decode(Coded kind, uint raw)
    {
        int bits = CodedBits[(int)kind];
        uint tag = raw & ((1u << bits) - 1);
        uint row = raw >> bits;
        byte[] tables = CodedTables[(int)kind];
        if (tag >= tables.Length || IsUnused(tables[tag]))
        {
            if (row == 0)
                return 0;
            throw new MetadataException("bad coded index tag");
        }
        return Token.Make((TableId)tables[tag], row);
    }

    public static uint Encode(Coded kind, uint token)
    {
        if (Token.IsNil(token))
            return 0;
        byte[] tables = CodedTables[(int)kind];
        TableId t = Token.Table(token);
        for (uint i = 0; i < tables.Length; ++i)
            if (tables[i] == (byte)t)
                return (Token.Row(token) << CodedBits[(int)kind]) | i;
        throw new MetadataException("table " + t + " cannot be coded as " + kind);
    }

    public static bool IsSorted(TableId t)
    {
        switch (t)
        {
            case TableId.InterfaceImpl:
            case TableId.Constant:
            case TableId.CustomAttribute:
            case TableId.FieldMarshal:
            case TableId.DeclSecurity:
            case TableId.ClassLayout:
            case TableId.FieldLayout:
            case TableId.MethodSemantics:
            case TableId.MethodImpl:
            case TableId.ImplMap:
            case TableId.FieldRva:
            case TableId.NestedClass:
            case TableId.GenericParam:
            case TableId.GenericParamConstraint:
                return true;
        }
        return false;
    }
}
