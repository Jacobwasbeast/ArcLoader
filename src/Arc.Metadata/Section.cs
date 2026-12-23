namespace Arc.Metadata;

public sealed class Section
{
    public string Name { get; internal set; }
    public uint VirtualAddress { get; internal set; }
    public uint VirtualSize { get; internal set; }
    public uint RawPointer { get; internal set; }
    public uint RawSize { get; internal set; }
    public uint Characteristics { get; internal set; }
}
