using System.Collections.Generic;

namespace Arc.Loader;

public sealed class LoadPlan
{
    public List<ModEntry> Mods = new List<ModEntry>();
    public List<string> Errors = new List<string>();
    public List<string> Warnings = new List<string>();
    public bool Ok => Errors.Count == 0;
}
