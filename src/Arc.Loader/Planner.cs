using System.Collections.Generic;

namespace Arc.Loader;

public static class Planner
{
    public static LoadPlan Plan(List<ModEntry> builtIn, List<ModEntry> found, string platform, List<string> scanErrors,
        bool dedicatedServer = false, string gameBuild = null)
    {
        LoadPlan plan = new LoadPlan();
        plan.Errors.AddRange(scanErrors);
        Dictionary<string, ModEntry> byId = new Dictionary<string, ModEntry>();
        List<ModEntry> all = new List<ModEntry>();
        all.AddRange(builtIn);
        all.AddRange(found);
        for (int i = 0; i < all.Count; ++i)
        {
            ModEntry e = all[i];
            if (!e.Manifest.RunsIn(dedicatedServer))
                continue;
            if (byId.TryGetValue(e.Manifest.Id, out ModEntry other))
            {
                if (other.BuiltIn && !e.BuiltIn)
                {
                    plan.Warnings.Add(e.Folder + " is skipped: " + e.Manifest.Id + " is already built in");
                    continue;
                }

                plan.Errors.Add("mod id " + e.Manifest.Id + " is used by both " + other.Folder + " and " + e.Folder);
                continue;
            }

            if (e.Manifest.Platforms.Count > 0 && !e.Manifest.Platforms.Contains(platform))
            {
                plan.Errors.Add(e.Manifest.Id + " does not support the " + platform + " platform");
                continue;
            }

            List<string> builds = e.Manifest.GameBuilds;
            if (builds.Count != 0 && !builds.Contains(gameBuild))
                plan.Errors.Add(e.Manifest.Id + " needs Consoles Forever build " + string.Join(" or ", builds) +
                                (string.IsNullOrEmpty(gameBuild) ? ", but the game has no build ID" :
                                    ", but " + gameBuild + " is installed"));

            byId[e.Manifest.Id] = e;
        }

        List<string> ids = new List<string>(byId.Keys);
        ids.Sort((a, b) =>
        {
            bool ba = byId[a].BuiltIn, bb = byId[b].BuiltIn;
            if (ba != bb)
                return ba ? -1 : 1;
            return string.CompareOrdinal(a, b);
        });
        for (int i = 0; i < ids.Count; ++i)
        {
            ModEntry provider = byId[ids[i]];
            List<string> provided = provider.Manifest.Provides;
            for (int j = 0; j < provided.Count; ++j)
            {
                string id = provided[j];
                if (byId.TryGetValue(id, out ModEntry other))
                    plan.Errors.Add("mod id " + id + " is claimed by both " + other.Manifest.Id + " (" +
                                    other.Folder + ") and " + provider.Manifest.Id + " (" + provider.Folder + ")");
                else
                    byId.Add(id, provider);
            }
        }

        if (!plan.Ok)
            return plan;
        for (int i = 0; i < ids.Count; ++i)
        {
            Manifest manifest = byId[ids[i]].Manifest;
            for (int d = 0; d < manifest.Depends.Count; ++d)
                CheckDependency(manifest.Id, manifest.Depends[d], byId, plan);
        }

        if (!plan.Ok)
            return plan;
        Dictionary<string, int> state = new Dictionary<string, int>();
        for (int i = 0; i < ids.Count; ++i)
            Visit(ids[i], byId, state, plan, new List<string>());
        for (int i = 0; i < plan.Mods.Count; ++i)
            plan.Mods[i].Order = i;
        return plan;
    }

    private static void CheckDependency(string owner, ModDependency dependency, Dictionary<string, ModEntry> mods,
        LoadPlan plan)
    {
        string requirement = dependency.ModId + " " + dependency.Range;
        bool installed = mods.TryGetValue(dependency.ModId, out ModEntry target);
        if (installed && target.Manifest.Id != dependency.ModId)
            requirement += " (provided by " + target.Manifest.Id + ")";
        bool matches = installed && VersionRange.Satisfies(target.Manifest.Version, dependency.Range);
        if (dependency.Kind == DependencyKind.Conflict || dependency.Kind == DependencyKind.Breaks)
        {
            if (matches)
            {
                List<string> messages = dependency.Kind == DependencyKind.Breaks ? plan.Errors : plan.Warnings;
                messages.Add(owner + " is incompatible with " + requirement + " (installed " + target.Manifest.Version +
                             ")");
            }

            return;
        }

        if (matches || (!installed && dependency.Kind == DependencyKind.Suggested))
            return;
        string reason = installed ? ", but " + target.Manifest.Version + " is installed" : ", which is not installed";
        if (dependency.Kind == DependencyKind.Required)
            plan.Errors.Add(owner + " needs " + requirement + reason);
        else
            plan.Warnings.Add(owner + (dependency.Kind == DependencyKind.Recommended ? " recommends " : " suggests ") +
                              requirement + reason);
    }

    private static void Visit(string id, Dictionary<string, ModEntry> byId, Dictionary<string, int> state,
        LoadPlan plan, List<string> path)
    {
        if (state.TryGetValue(id, out int s))
        {
            if (s == 1)
                plan.Errors.Add("dependency cycle: " + string.Join(" -> ", path) + " -> " + id);
            return;
        }

        state[id] = 1;
        path.Add(id);
        ModEntry e = byId[id];
        List<string> deps = new List<string>();
        for (int d = 0; d < e.Manifest.Depends.Count; ++d)
            if (e.Manifest.Depends[d].Kind == DependencyKind.Required)
                deps.Add(byId[e.Manifest.Depends[d].ModId].Manifest.Id);
        deps.Sort(string.CompareOrdinal);
        for (int d = 0; d < deps.Count; ++d)
            Visit(deps[d], byId, state, plan, path);
        path.RemoveAt(path.Count - 1);
        state[id] = 2;
        plan.Mods.Add(e);
    }
}
