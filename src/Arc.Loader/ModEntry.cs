namespace Arc.Loader;

public sealed class ModEntry
{
    public Manifest Manifest { get; init; }
    public string Folder { get; init; }
    public byte[] Assembly { get; init; }
    public bool BuiltIn { get; init; }
    public int Order { get; internal set; }
}
