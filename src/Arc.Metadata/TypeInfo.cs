using System.Collections.Generic;

namespace Arc.Metadata;

public sealed class TypeInfo
{
    public uint Token;
    public uint Row;
    public string Namespace;
    public string Name;
    public string FullName;
    public uint Flags;
    public uint Extends;
    public uint FieldStart;
    public uint FieldEnd;
    public uint MethodStart;
    public uint MethodEnd;
    public TypeInfo Outer;
    public List<TypeInfo> Nested = new List<TypeInfo>();

    public bool IsInterface => (Flags & 0x20) != 0;
    public bool IsAbstract => (Flags & 0x80) != 0;
    public bool IsSealed => (Flags & 0x100) != 0;
}
