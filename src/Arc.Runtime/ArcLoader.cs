using System.Collections.Generic;

namespace Arc;

public sealed class ArcLoader
{
    private static readonly ArcLoader sInstance = new ArcLoader();

    private ArcLoader()
    {
    }

    public static ArcLoader getInstance()
    {
        return sInstance;
    }

    public bool isModLoaded(string id)
    {
        return ModLoader.Find(id) != null;
    }

    public ModContainer getModContainer(string id)
    {
        return ModLoader.Find(id);
    }

    public List<ModContainer> getAllMods()
    {
        return new List<ModContainer>(ModLoader.Mods);
    }

    public EnvType getEnvironmentType()
    {
        return ModLoader.Environment;
    }

    public string getGameDir()
    {
        return ModLoader.GameDir;
    }

    public string getConfigDir()
    {
        return ModLoader.ConfigDir;
    }

    public List<T> getEntrypoints<T>(string key) where T : class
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
