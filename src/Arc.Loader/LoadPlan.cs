using System.Collections.Generic;

namespace Arc.Loader;

public sealed class LoadPlan
{
    public string Platform { get; init; }
    public List<ModEntry> Mods { get; } = new List<ModEntry>();
    public List<string> Errors { get; } = new List<string>();
    public List<string> Warnings { get; } = new List<string>();
    public bool Ok => Errors.Count == 0;
}
