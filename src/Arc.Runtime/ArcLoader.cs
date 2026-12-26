using System;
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

    public ModContainer InitializingMod => ModLoader.Initializing;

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
        List<EntrypointContainer<T>> containers = GetEntrypointContainers<T>(key);
        List<T> found = new List<T>(containers.Count);
        for (int i = 0; i < containers.Count; ++i)
            found.Add(containers[i].Entrypoint);
        return found;
    }

    public List<EntrypointContainer<T>> GetEntrypointContainers<T>(string key) where T : class
    {
        List<EntrypointContainer<T>> found = new List<EntrypointContainer<T>>();
        List<ModContainer> mods = ModLoader.Mods;
        for (int i = 0; i < mods.Count; ++i)
        {
            List<KeyValuePair<string, object>> entries = mods[i].Entrypoints;
            for (int e = 0; e < entries.Count; ++e)
            {
                if (entries[e].Key != key)
                    continue;
                if (entries[e].Value is T typed)
                    found.Add(new EntrypointContainer<T>(mods[i], typed));
                else
                    Log.Warn("arcloader", ModLoader.Describe(mods[i], key, entries[e].Value) +
                                          " does not implement " + typeof(T).FullName);
            }
        }

        return found;
    }

    public void InvokeEntrypoints<T>(string key, Action<T> invoke) where T : class
    {
        if (invoke == null)
            throw new ArgumentNullException(nameof(invoke));
        List<EntrypointContainer<T>> containers = GetEntrypointContainers<T>(key);
        ModInitializationException first = null;
        for (int i = 0; i < containers.Count; ++i)
        {
            EntrypointContainer<T> container = containers[i];
            try
            {
                invoke(container.Entrypoint);
            }
            catch (Exception error)
            {
                ModInitializationException failure = ModLoader.Failure(
                    "Could not run " + ModLoader.Describe(container.Provider, key, container.Entrypoint), error);
                first ??= failure;
            }
        }

        if (first != null)
            throw first;
    }
}
