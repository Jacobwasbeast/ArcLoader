using System.Collections.Generic;

namespace Arc.Metadata;

public sealed class TypeInfo
{
    public uint Token { get; internal set; }
    public uint Row { get; internal set; }
    public string Namespace { get; internal set; }
    public string Name { get; internal set; }
    public string FullName { get; internal set; }
    public uint Flags { get; internal set; }
    public uint Extends { get; internal set; }
    public uint FieldStart { get; internal set; }
    public uint FieldEnd { get; internal set; }
    public uint MethodStart { get; internal set; }
    public uint MethodEnd { get; internal set; }
    public TypeInfo Outer { get; internal set; }
    public List<TypeInfo> Nested { get; } = new List<TypeInfo>();

    public bool IsInterface => (Flags & 0x20) != 0;
    public bool IsAbstract => (Flags & 0x80) != 0;
    public bool IsSealed => (Flags & 0x100) != 0;
}
