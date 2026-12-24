using System.Collections.Generic;

namespace Arc.Loader;

public sealed class LoadPlan
{
    public string Platform { get; init; }
    public List<ModEntry> Mods { get; } = new List<ModEntry>();
    public List<string> Errors { get; } = new List<string>();
    public List<string> Warnings { get; } = new List<string>();
    public bool Ok => Errors.Count == 0;

    internal HashSet<string> LoadedIds()
    {
        HashSet<string> ids = new HashSet<string>();
        foreach (ModEntry mod in Mods)
        {
            ids.Add(mod.Manifest.Id);
            ids.UnionWith(mod.Manifest.Provides);
        }

        return ids;
    }
}
