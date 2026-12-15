using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

public sealed class BootEntry
{
    public string Id;
    public string Name;
    public string Version;
    public string Description;
    public string Folder;
    public string Authors;
    public string Icon;
    public string Depends;
    public List<KeyValuePair<string, string>> Entrypoints = new List<KeyValuePair<string, string>>();
    public Image Assembly;
}
