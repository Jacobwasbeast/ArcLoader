using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

public sealed class BootEntry
{
    public string Id { get; init; }
    public string Name { get; init; }
    public string Version { get; init; }
    public string Description { get; init; }
    public string Folder { get; init; }
    public string Authors { get; init; }
    public string Icon { get; init; }
    public string Contributors { get; init; }
    public string Parent { get; init; }
    public string License { get; init; }
    public string Contact { get; init; }
    public string Custom { get; init; }
    public List<string> Provides { get; init; } = new List<string>();
    public string Depends { get; init; }
    public List<KeyValuePair<string, string>> Entrypoints { get; init; } = new List<KeyValuePair<string, string>>();
    public Image Assembly { get; init; }
    public string OlderGameVersion { get; init; }
}
