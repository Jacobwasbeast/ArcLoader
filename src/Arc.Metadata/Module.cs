using System.Collections.Generic;
using System.Text;

namespace Arc.Metadata;

public sealed class Module
{
    public Image Image { get; }
    public string AssemblyName { get; }
    public List<TypeInfo> Types { get; } = new List<TypeInfo>();
    private readonly Dictionary<string, TypeInfo> _byName = new Dictionary<string, TypeInfo>();
    private uint[] _methodOwner;
    private uint[] _fieldOwner;
    private Dictionary<uint, List<CustomAttr>> _attributes;

    public Module(Image image)
    {
        Image = image;
        AssemblyName = image.AssemblyName;
        int count = image.RowCount(TableId.TypeDef);
        for (uint row = 1; row <= count; ++row)
        {
            uint[] r = image.Row(TableId.TypeDef, row);
            TypeInfo t = new TypeInfo();
            t.Row = row;
            t.Token = Token.Make(TableId.TypeDef, row);
            t.Flags = r[0];
            t.Name = image.String(r[1]);
            t.Namespace = image.String(r[2]);
            t.Extends = r[3];
            t.FieldStart = Token.Row(r[4]);
            t.MethodStart = Token.Row(r[5]);
            if (row < count)
            {
                uint[] next = image.Row(TableId.TypeDef, row + 1);
                t.FieldEnd = Token.Row(next[4]);
                t.MethodEnd = Token.Row(next[5]);
            }
            else
            {
                t.FieldEnd = (uint)image.RowCount(TableId.Field) + 1;
                t.MethodEnd = (uint)image.RowCount(TableId.MethodDef) + 1;
            }

            Types.Add(t);
        }

        int nested = image.RowCount(TableId.NestedClass);
        for (uint i = 1; i <= nested; ++i)
        {
            uint[] r = image.Row(TableId.NestedClass, i);
            TypeInfo inner = Types[(int)Token.Row(r[0]) - 1];
            TypeInfo outer = Types[(int)Token.Row(r[1]) - 1];
            inner.Outer = outer;
            outer.Nested.Add(inner);
        }

        for (int i = 0; i < Types.Count; ++i)
        {
            TypeInfo t = Types[i];
            t.FullName = FullNameOf(t);
            _byName[t.FullName] = t;
        }
    }

    private static string FullNameOf(TypeInfo t)
    {
        if (t.Outer != null)
            return FullNameOf(t.Outer) + "/" + t.Name;
        return t.Namespace.Length > 0 ? t.Namespace + "." + t.Name : t.Name;
    }

    public TypeInfo FindType(string fullName)
    {
        return _byName.TryGetValue(fullName, out TypeInfo t) ? t : null;
    }

    public TypeInfo TypeOf(uint typeDefToken)
    {
        return Types[(int)Token.Row(typeDefToken) - 1];
    }

    public uint MethodOwner(uint methodRow)
    {
        if (_methodOwner == null)
        {
            _methodOwner = new uint[Image.RowCount(TableId.MethodDef) + 2];
            for (int i = 0; i < Types.Count; ++i)
                for (uint m = Types[i].MethodStart; m < Types[i].MethodEnd; ++m)
                    _methodOwner[m] = Types[i].Row;
        }

        return _methodOwner[methodRow];
    }

    public uint FieldOwner(uint fieldRow)
    {
        if (_fieldOwner == null)
        {
            _fieldOwner = new uint[Image.RowCount(TableId.Field) + 2];
            for (int i = 0; i < Types.Count; ++i)
                for (uint f = Types[i].FieldStart; f < Types[i].FieldEnd; ++f)
                    _fieldOwner[f] = Types[i].Row;
        }

        return _fieldOwner[fieldRow];
    }

    public bool ReferencesMember(string typeName, string memberName)
    {
        bool any = memberName == "*";
        string getter = any ? null : "get_" + memberName;
        string setter = any ? null : "set_" + memberName;
        int n = Image.RowCount(TableId.MemberRef);
        for (uint i = 1; i <= n; ++i)
        {
            uint[] r = Image.Row(TableId.MemberRef, i);
            if (!any)
            {
                string name = Image.String(r[1]);
                if (name != memberName && name != getter && name != setter)
                    continue;
            }
            TableId parent = Token.Table(r[0]);
            if ((parent == TableId.TypeRef || parent == TableId.TypeDef) && TypeName(r[0]) == typeName)
                return true;
        }

        return false;
    }

    public string MethodName(uint methodRow)
    {
        return Image.String(Image.Row(TableId.MethodDef, methodRow)[3]);
    }

    public uint MethodFlags(uint methodRow)
    {
        return Image.Row(TableId.MethodDef, methodRow)[2];
    }

    public MethodSig MethodSignature(uint methodRow)
    {
        BlobReader r = Image.Blob(Image.Row(TableId.MethodDef, methodRow)[4]);
        return MethodSig.Read(ref r);
    }

    public string FieldName(uint fieldRow)
    {
        return Image.String(Image.Row(TableId.Field, fieldRow)[1]);
    }

    public SigType FieldType(uint fieldRow)
    {
        BlobReader r = Image.Blob(Image.Row(TableId.Field, fieldRow)[2]);
        if (r.Byte() != 0x06)
            throw new MetadataException(Image.Name + ": bad field signature");
        return SigType.Read(ref r);
    }

    public string TypeName(uint token)
    {
        TableId t = Token.Table(token);
        if (t == TableId.TypeDef)
            return TypeOf(token).FullName;
        if (t == TableId.TypeRef)
        {
            uint[] r = Image.Row(token);
            string name = Image.String(r[1]);
            string ns = Image.String(r[2]);
            if (Token.Table(r[0]) == TableId.TypeRef && !Token.IsNil(r[0]))
                return TypeName(r[0]) + "/" + name;
            return ns.Length > 0 ? ns + "." + name : name;
        }

        if (t == TableId.TypeSpec)
        {
            BlobReader b = Image.Blob(Image.Row(token)[0]);
            return SigType.Read(ref b).Describe(this);
        }

        throw new MetadataException("not a type token: " + token.ToString("x8"));
    }

    public string ScopeOf(uint token)
    {
        TableId t = Token.Table(token);
        if (t == TableId.TypeDef)
            return AssemblyName;
        if (t != TableId.TypeRef)
            throw new MetadataException("scope of a non-reference type");
        uint scope = Image.Row(token)[0];
        TableId st = Token.Table(scope);
        if (st == TableId.TypeRef)
            return ScopeOf(scope);
        if (st == TableId.AssemblyRef)
            return Image.String(Image.Row(scope)[6]);
        if (st == TableId.Module || Token.IsNil(scope))
            return AssemblyName;
        throw new MetadataException("unsupported type reference scope " + st);
    }

    public List<CustomAttr> AttributesOf(uint parent)
    {
        if (_attributes == null)
        {
            _attributes = new Dictionary<uint, List<CustomAttr>>();
            int n = Image.RowCount(TableId.CustomAttribute);
            for (uint i = 1; i <= n; ++i)
            {
                uint[] r = Image.Row(TableId.CustomAttribute, i);
                if (!_attributes.TryGetValue(r[0], out List<CustomAttr> list))
                {
                    list = new List<CustomAttr>();
                    _attributes[r[0]] = list;
                }

                list.Add(new CustomAttr { Parent = r[0], Ctor = r[1], Blob = r[2] });
            }
        }

        return _attributes.TryGetValue(parent, out List<CustomAttr> found) ? found : new List<CustomAttr>();
    }

    public uint AttributeType(CustomAttr a)
    {
        TableId t = Token.Table(a.Ctor);
        if (t == TableId.MemberRef)
            return Image.Row(a.Ctor)[0];
        if (t == TableId.MethodDef)
            return Types[(int)MethodOwner(Token.Row(a.Ctor)) - 1].Token;
        throw new MetadataException("bad attribute constructor");
    }

    public string AttributeTypeName(CustomAttr a)
    {
        return TypeName(AttributeType(a));
    }

    public MethodSig AttributeCtorSig(CustomAttr a)
    {
        TableId t = Token.Table(a.Ctor);
        BlobReader r = t == TableId.MemberRef ? Image.Blob(Image.Row(a.Ctor)[2]) : Image.Blob(Image.Row(a.Ctor)[4]);
        return MethodSig.Read(ref r);
    }

    public string MethodKey(uint methodRow)
    {
        TypeInfo owner = Types[(int)MethodOwner(methodRow) - 1];
        MethodSig sig = MethodSignature(methodRow);
        StringBuilder sb = new StringBuilder();
        sb.Append(owner.FullName).Append("::").Append(MethodName(methodRow)).Append('(');
        for (int i = 0; i < sig.Params.Length; ++i)
        {
            if (i > 0)
                sb.Append(',');
            sig.Params[i].Describe(sb, this);
        }

        sb.Append(')');
        return sb.ToString();
    }

    public string ParamName(uint methodRow, int index)
    {
        uint token = ParamToken(methodRow, index);
        return token == 0 ? null : Image.String(Image.Row(token)[2]);
    }

    public uint ParamToken(uint methodRow, int index)
    {
        uint start = Token.Row(Image.Row(TableId.MethodDef, methodRow)[5]);
        uint end = methodRow < Image.RowCount(TableId.MethodDef)
            ? Token.Row(Image.Row(TableId.MethodDef, methodRow + 1)[5])
            : (uint)Image.RowCount(TableId.Param) + 1;
        for (uint p = start; p < end; ++p)
        {
            if (Image.Row(TableId.Param, p)[1] == index + 1)
                return Token.Make(TableId.Param, p);
        }

        return 0;
    }
}
