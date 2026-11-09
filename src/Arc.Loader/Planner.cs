using System.Collections.Generic;

namespace Arc.Loader;

public static class Planner
{
    public static LoadPlan Plan(List<ModEntry> builtIn, List<ModEntry> found, string platform, List<string> scanErrors, bool dedicatedServer = false)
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
            byId[e.Manifest.Id] = e;
        }
        foreach (ModEntry e in byId.Values)
            for (int d = 0; d < e.Manifest.Depends.Count; ++d)
            {
                Dependency dep = e.Manifest.Depends[d];
                if (!byId.TryGetValue(dep.Id, out ModEntry target))
                {
                    if (!dep.Optional)
                        plan.Errors.Add(e.Manifest.Id + " needs " + dep.Id + " " + dep.Range + ", which is not installed");
                    continue;
                }
                if (!VersionRange.Satisfies(target.Manifest.Version, dep.Range))
                    plan.Errors.Add(e.Manifest.Id + " needs " + dep.Id + " " + dep.Range + ", but " + target.Manifest.Version + " is installed");
            }
        if (!plan.Ok)
            return plan;
        Dictionary<string, int> state = new Dictionary<string, int>();
        List<string> ids = new List<string>(byId.Keys);
        ids.Sort((a, b) =>
        {
            bool ba = byId[a].BuiltIn, bb = byId[b].BuiltIn;
            if (ba != bb)
                return ba ? -1 : 1;
            return string.CompareOrdinal(a, b);
        });
        for (int i = 0; i < ids.Count; ++i)
            Visit(ids[i], byId, state, plan, new List<string>());
        for (int i = 0; i < plan.Mods.Count; ++i)
            plan.Mods[i].Order = i;
        return plan;
    }

    private static void Visit(string id, Dictionary<string, ModEntry> byId, Dictionary<string, int> state, LoadPlan plan, List<string> path)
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
            if (byId.ContainsKey(e.Manifest.Depends[d].Id))
                deps.Add(e.Manifest.Depends[d].Id);
        deps.Sort(string.CompareOrdinal);
        for (int d = 0; d < deps.Count; ++d)
            Visit(deps[d], byId, state, plan, path);
        path.RemoveAt(path.Count - 1);
        state[id] = 2;
        plan.Mods.Add(e);
    }
}
