using System;
using System.Collections.Generic;

namespace Arc;

public static class ModLoader
{
    private static readonly List<ModContainer> sMods = new List<ModContainer>();
    private static bool sInitialised;
    private static string sConstructing;
    private static bool sBootstrapped;
    private static ILogSink sLog;

    internal static List<ModContainer> Mods
    {
        get
        {
            EnsureRegistered();
            return sMods;
        }
    }
    internal static EnvType Environment { get; private set; } = EnvType.CLIENT;
    internal static string GameDir { get; private set; } = "";
    internal static string ConfigDir { get; private set; } = "config";

    public static bool Initialised => sInitialised;
    public static int Count => Mods.Count;

    public static bool HasLog => sLog != null;

    public static void SetLog(ILogSink sink)
    {
        sLog = sink;
    }

    public static void SetEnvironment(EnvType environment)
    {
        Environment = environment;
    }

    public static void SetPaths(string gameDir, string configDir)
    {
        GameDir = gameDir ?? "";
        ConfigDir = configDir ?? "";
    }

    public static void Register(string id, string name, string version, string description, string folder, string authors, string icon, string depends)
    {
        List<Person> people = new List<Person>();
        if (!string.IsNullOrEmpty(authors))
        {
            string[] parts = authors.Split('\n');
            for (int i = 0; i < parts.Length; ++i)
                if (parts[i].Length != 0)
                    people.Add(new Person(parts[i]));
        }
        sMods.Add(new ModContainer(new ModMetadata(id, name, version, description, people, icon, ModDependency.Decode(depends)), folder));
    }

    public static void ConstructingEntrypoint(string id, string key, string typeName)
    {
        ModContainer mod = Find(id);
        sConstructing = Describe(mod, key, typeName);
    }

    private static string Describe(ModContainer mod, string key, string typeName)
    {
        ModMetadata metadata = mod.getMetadata();
        string side = Environment == EnvType.SERVER ? "server" : "client";
        return metadata.getId() + " " + metadata.getVersion() + " (" + side + ", " + key + " entrypoint " + typeName + ")";
    }

    public static void AddEntrypoint(string id, string key, object instance)
    {
        ModContainer mod = Find(id);
        if (mod == null)
            throw new InvalidOperationException("entrypoint for unknown mod " + id);
        if (instance == null)
            throw new ArgumentNullException(nameof(instance));
        mod.Entrypoints.Add(new KeyValuePair<string, object>(key, instance));
        sConstructing = null;
    }

    public static void Bootstrap()
    {
    }

    public static void BootstrapEntrypoints()
    {
    }

    internal static ModContainer Find(string id)
    {
        List<ModContainer> mods = Mods;
        for (int i = 0; i < mods.Count; ++i)
            if (mods[i].getMetadata().getId() == id)
                return mods[i];
        return null;
    }

    private static void EnsureRegistered()
    {
        if (sBootstrapped)
            return;
        sBootstrapped = true;
        Bootstrap();
    }

    public static void InitializeAll()
    {
        if (sInitialised)
            return;
        sInitialised = true;
        EnsureRegistered();
        try
        {
            BootstrapEntrypoints();
        }
        catch (Exception error)
        {
            Log.Error("arcloader", "Could not construct " + sConstructing + ": " + error.Message);
            throw;
        }
        Log.Info("arcloader", "loading " + sMods.Count + " mods");
        Run("main");
        Run(Environment == EnvType.SERVER ? "server" : "client");
    }

    private static void Run(string key)
    {
        for (int i = 0; i < sMods.Count; ++i)
        {
            ModContainer mod = sMods[i];
            List<KeyValuePair<string, object>> entries = mod.Entrypoints;
            for (int e = 0; e < entries.Count; ++e)
            {
                if (entries[e].Key != key)
                    continue;
                object instance = entries[e].Value;
                try
                {
                    if (key == "main")
                        ((ModInitializer)instance).onInitialize();
                    else if (key == "client")
                        ((ClientModInitializer)instance).onInitializeClient();
                    else
                        ((DedicatedServerModInitializer)instance).onInitializeServer();
                }
                catch (Exception error)
                {
                    string entry = Describe(mod, key, instance.GetType().FullName);
                    Log.Error("arcloader", "Could not initialize " + entry + ": " + error.Message);
                    throw;
                }
                Log.Info("arcloader", "ran " + key + " entrypoint of " + mod.getMetadata().getId());
            }
        }
    }

    internal static void Write(string level, string source, string message)
    {
        if (sLog != null)
            sLog.Write("[" + level + "] [" + source + "] " + message);
    }
}
