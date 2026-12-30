using System;
using System.Collections.Generic;

namespace Arc;

internal static class ModLoader
{
    private static readonly List<ModContainer> s_mods = new List<ModContainer>();
    private static bool s_initialised;
    private static string s_constructing;
    private static bool s_bootstrapped;
    private static ILogSink s_log;

    internal static List<ModContainer> Mods
    {
        get
        {
            EnsureRegistered();
            return s_mods;
        }
    }

    internal static ModContainer Initializing { get; private set; }

    internal static EnvType Environment { get; private set; } = EnvType.Client;
    internal static string GameDir { get; private set; } = "";
    internal static string InstallationId { get; set; }
    internal static string Platform { get; private set; } = "";
    internal static bool IsDevelopment { get; set; }
    internal static string ConfigDir { get; private set; } = "config";

    public static void SetLog(ILogSink sink)
    {
        s_log = sink;
    }

    public static void SetEnvironment(EnvType environment)
    {
        Environment = environment;
    }

    public static void SetPlatform(string platform)
    {
        Platform = platform ?? "";
    }

    public static void SetPaths(string gameDir, string configDir)
    {
        GameDir = gameDir ?? "";
        ConfigDir = configDir ?? "";
    }

    public static void Register(string id, string name, string version, string description, string folder,
        string authors, string icon, string depends)
    {
        s_mods.Add(new ModContainer(
            new ModMetadata(id, name, version, description, Person.Decode(authors), icon, ModDependency.Decode(depends)),
            folder));
    }

    public static void Provide(string id, string alias)
    {
        Find(id).Metadata.Provide(alias);
    }

    public static void SetDetails(string id, string contributors, string parent, string license, string contact,
        string custom)
    {
        ModContainer mod = Find(id);
        mod.ParentId = parent;
        mod.Metadata.SetDetails(Person.Decode(contributors), license, contact, custom);
    }

    public static void SetOlderGame(string id, string version)
    {
        Find(id).Metadata.OlderGameVersion = version;
    }

    public static void ConstructingEntrypoint(string id, string key, string typeName)
    {
        ModContainer mod = Find(id);
        s_constructing = Describe(mod, key, typeName);
    }

    private static string Describe(ModContainer mod, string key, string typeName)
    {
        ModMetadata metadata = mod.Metadata;
        string side = Environment == EnvType.Server ? "server" : "client";
        return metadata.Id + " " + metadata.Version + " (" + side + ", " + key + " entrypoint " + typeName + ")";
    }

    internal static string Describe(ModContainer mod, string key, object instance)
    {
        return Describe(mod, key, instance.GetType().FullName);
    }

    public static void AddEntrypoint(string id, string key, object instance)
    {
        ModContainer mod = Find(id);
        if (mod == null)
            throw new InvalidOperationException("entrypoint for unknown mod " + id);
        if (instance == null)
            throw new ArgumentNullException(nameof(instance));
        mod.Entrypoints.Add(new KeyValuePair<string, object>(key, instance));
        s_constructing = null;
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
            if (mods[i].Metadata.Matches(id))
                return mods[i];
        return null;
    }

    private static void EnsureRegistered()
    {
        if (s_bootstrapped)
            return;
        s_bootstrapped = true;
        Bootstrap();
    }

    public static void InitializeAll()
    {
        if (s_initialised)
            return;
        s_initialised = true;
        EnsureRegistered();
        try
        {
            BootstrapEntrypoints();
        }
        catch (Exception error)
        {
            throw Failure("Could not construct " + s_constructing, error);
        }

        Log.Info("arcloader", "loading " + s_mods.Count + " mods");
        Run("main");
        Run(Environment == EnvType.Server ? "server" : "client");
    }

    internal static ModInitializationException Failure(string operation, Exception error)
    {
        var failure = new ModInitializationException(operation, error);
        Log.Error("arcloader", failure.Message);
        return failure;
    }

    private static void Run(string key)
    {
        for (int i = 0; i < s_mods.Count; ++i)
        {
            ModContainer mod = s_mods[i];
            List<KeyValuePair<string, object>> entries = mod.Entrypoints;
            for (int e = 0; e < entries.Count; ++e)
            {
                if (entries[e].Key != key)
                    continue;
                object instance = entries[e].Value;
                Initializing = mod;
                try
                {
                    if (key == "main")
                        ((IModInitializer)instance).OnInitialize();
                    else if (key == "client")
                        ((IClientModInitializer)instance).OnInitializeClient();
                    else
                        ((IDedicatedServerModInitializer)instance).OnInitializeServer();
                }
                catch (Exception error)
                {
                    string entry = Describe(mod, key, instance);
                    throw Failure("Could not initialize " + entry, error);
                }
                finally
                {
                    Initializing = null;
                }

                Log.Info("arcloader", "ran " + key + " entrypoint of " + mod.Metadata.Id);
            }
        }
    }

    internal static void Write(string level, string source, string message)
    {
        if (s_log != null)
            s_log.Write(level, source, message);
    }
}
