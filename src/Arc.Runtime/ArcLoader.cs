using System.Collections.Generic;

namespace Arc;

public sealed class ArcLoader
{
    private ArcLoader()
    {
    }

    public static ArcLoader Instance { get; } = new ArcLoader();

    public bool IsModLoaded(string id)
    {
        return ModLoader.Find(id) != null;
    }

    public ModContainer GetModContainer(string id)
    {
        return ModLoader.Find(id);
    }

    public List<ModContainer> AllMods => ModLoader.Mods.GetRange(0, ModLoader.Mods.Count);

    public EnvType EnvironmentType => ModLoader.Environment;

    public string Platform => ModLoader.Platform;

    public bool IsDevelopment => ModLoader.IsDevelopment;

    public string GameDir => ModLoader.GameDir;

    public string ConfigDir => ModLoader.ConfigDir;

    public string InstallationConfigDir => string.IsNullOrEmpty(ModLoader.InstallationId)
        ? ConfigDir
        : ConfigDir + "/installations/" + ModLoader.InstallationId;

    public List<T> GetEntrypoints<T>(string key) where T : class
    {
        List<T> found = new List<T>();
        List<ModContainer> mods = ModLoader.Mods;
        for (int i = 0; i < mods.Count; ++i)
        {
            List<KeyValuePair<string, object>> entries = mods[i].Entrypoints;
            for (int e = 0; e < entries.Count; ++e)
                if (entries[e].Key == key && entries[e].Value is T typed)
                    found.Add(typed);
        }

        return found;
    }
}
