namespace Arc.Loader;

public sealed class ModEntry
{
    public Manifest Manifest { get; init; }
    public string Folder { get; init; }
    public byte[] Assembly { get; init; }
    public bool BuiltIn { get; init; }
    public ModEntry Parent { get; init; }
    public int Order { get; internal set; }
    public string OlderGameVersion { get; internal set; }
    public string Label => Manifest.Name + " " + Manifest.Version;

    internal ModEntry WithAssembly(byte[] assembly)
    {
        return new ModEntry
        {
            Manifest = Manifest,
            Folder = Folder,
            Assembly = assembly,
            BuiltIn = BuiltIn,
            Parent = Parent,
            Order = Order,
            OlderGameVersion = OlderGameVersion
        };
    }
}
