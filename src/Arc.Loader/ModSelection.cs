using System.Collections.Generic;

namespace Arc.Loader;

internal sealed class ModSelection
{
    private readonly List<ModEntry> _candidates = new List<ModEntry>();
    private readonly Dictionary<string, string> _leftOut = new Dictionary<string, string>();

    public Dictionary<string, ModEntry> Mods { get; private set; } = new Dictionary<string, ModEntry>();

    public static ModSelection Choose(List<ModEntry> found, LoadPlan plan, bool dedicatedServer, string gameBuild,
        List<string> disabled)
    {
        ModSelection selection = new ModSelection();
        for (int i = 0; i < found.Count; ++i)
            if (found[i].Parent == null)
                selection.AddInstalled(found[i], plan, dedicatedServer, gameBuild, disabled);
        for (int i = 0; i < found.Count; ++i)
            if (found[i].Parent != null)
                selection.AddNested(found[i], plan.Platform, dedicatedServer, gameBuild, disabled);
        do
            selection.Pick(plan);
        while (plan.Ok && selection.DropUnusable());
        foreach (ModEntry mod in selection.Mods.Values)
            selection.ReportReplaced(mod, plan);
        return selection;
    }

    public string WhyMissing(string id)
    {
        return _leftOut.TryGetValue(id, out string reason) ? reason : "which is not installed";
    }

    private void AddInstalled(ModEntry mod, LoadPlan plan, bool dedicatedServer, string gameBuild,
        List<string> disabled)
    {
        Manifest manifest = mod.Manifest;
        if (!manifest.RunsIn(dedicatedServer))
            return;
        if (!mod.BuiltIn && disabled != null && disabled.Contains(manifest.Id))
        {
            _leftOut[manifest.Id] = "which is turned off";
            return;
        }

        ModEntry other = Installed(manifest.Id);
        if (other != null)
        {
            if (other.BuiltIn && !mod.BuiltIn)
                plan.Warnings.Add(mod.Folder + " is skipped: " + manifest.Id + " is already built in");
            else
                plan.Errors.Add("mod id " + manifest.Id + " is used by both " + other.Folder + " and " + mod.Folder);
            return;
        }

        string problem = TargetProblem(manifest, plan.Platform, gameBuild);
        if (problem != null)
            plan.Errors.Add(manifest.Id + " " + problem);
        else
            _candidates.Add(mod);
    }

    private void AddNested(ModEntry mod, string platform, bool dedicatedServer, string gameBuild,
        List<string> disabled)
    {
        Manifest manifest = mod.Manifest;
        if (!manifest.RunsIn(dedicatedServer))
            return;
        ModEntry installed = Installed(manifest.Id);
        if (installed != null && installed.BuiltIn)
            return;
        if (disabled != null && disabled.Contains(manifest.Id))
        {
            _leftOut[manifest.Id] = "which is turned off";
            return;
        }

        string problem = TargetProblem(manifest, platform, gameBuild);
        if (problem != null)
            LeaveOut(mod, problem);
        else
            _candidates.Add(mod);
    }

    private ModEntry Installed(string id)
    {
        for (int i = 0; i < _candidates.Count; ++i)
            if (_candidates[i].Parent == null && _candidates[i].Manifest.Id == id)
                return _candidates[i];
        return null;
    }

    private static string TargetProblem(Manifest manifest, string platform, string gameBuild)
    {
        if (!manifest.SupportsPlatform(platform))
            return "does not support the " + platform + " platform";
        List<string> builds = manifest.GameBuilds;
        if (builds.Count == 0 || builds.Contains(gameBuild))
            return null;
        return "needs Consoles Forever build " + string.Join(" or ", builds) +
               (string.IsNullOrEmpty(gameBuild) ? ", but the game has no build ID" :
                   ", but " + gameBuild + " is installed");
    }

    private void LeaveOut(ModEntry mod, string problem)
    {
        _leftOut[mod.Manifest.Id] = "and the copy in " + mod.Parent.Manifest.Id + " " + problem;
    }

    private void Pick(LoadPlan plan)
    {
        Dictionary<string, ModEntry> previous = null;
        for (int round = 0; round <= _candidates.Count + 1; ++round)
        {
            Dictionary<string, ModEntry> chosen = new Dictionary<string, ModEntry>();
            for (int i = 0; i < _candidates.Count; ++i)
            {
                ModEntry mod = _candidates[i];
                if (previous != null && mod.Parent != null && !IsChosen(previous, mod.Parent))
                    continue;
                if (!chosen.TryGetValue(mod.Manifest.Id, out ModEntry other) || IsNewer(mod, other))
                    chosen[mod.Manifest.Id] = mod;
            }

            if (previous != null && Same(previous, chosen))
            {
                Mods = chosen;
                return;
            }

            previous = chosen;
        }

        plan.Errors.Add("The bundled mods replace each other. Install one version of each mod.");
    }

    private bool DropUnusable()
    {
        Dictionary<string, ModEntry> available = new Dictionary<string, ModEntry>(Mods);
        foreach (ModEntry mod in Mods.Values)
            for (int i = 0; i < mod.Manifest.Provides.Count; ++i)
                available[mod.Manifest.Provides[i]] = mod;
        bool dropped = false;
        foreach (ModEntry mod in Mods.Values)
        {
            if (mod.Parent == null)
                continue;
            List<ModDependency> depends = mod.Manifest.Depends;
            for (int i = 0; i < depends.Count; ++i)
            {
                ModDependency need = depends[i];
                if (need.Kind != DependencyKind.Required || (available.TryGetValue(need.ModId, out ModEntry target) &&
                                                             VersionRange.Satisfies(target.Manifest.Version, need.Range)))
                    continue;
                LeaveOut(mod, "needs " + need.ModId + " " + need.Range);
                _candidates.Remove(mod);
                dropped = true;
                break;
            }
        }

        return dropped;
    }

    private void ReportReplaced(ModEntry mod, LoadPlan plan)
    {
        ModEntry installed = Installed(mod.Manifest.Id);
        if (installed != null && installed != mod)
            plan.Warnings.Add(installed.Folder + " is skipped: " + mod.Parent.Manifest.Id + " includes " +
                              mod.Manifest.Id + " " + mod.Manifest.Version + ", which is newer than " +
                              installed.Manifest.Version);
    }

    private static bool IsChosen(Dictionary<string, ModEntry> chosen, ModEntry mod)
    {
        return chosen.TryGetValue(mod.Manifest.Id, out ModEntry current) && current == mod;
    }

    private static bool IsNewer(ModEntry mod, ModEntry other)
    {
        SemVer.TryParse(mod.Manifest.Version, out SemVer version);
        SemVer.TryParse(other.Manifest.Version, out SemVer current);
        return SemVer.Compare(version, current) > 0;
    }

    private static bool Same(Dictionary<string, ModEntry> a, Dictionary<string, ModEntry> b)
    {
        if (a.Count != b.Count)
            return false;
        foreach (ModEntry mod in a.Values)
            if (!IsChosen(b, mod))
                return false;
        return true;
    }
}
