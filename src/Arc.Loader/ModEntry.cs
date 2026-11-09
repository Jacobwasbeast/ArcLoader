namespace Arc.Loader;

public sealed class ModEntry
{
    public Manifest Manifest;
    public string Folder;
    public byte[] Assembly;
    public bool BuiltIn;
    public int Order;
}
