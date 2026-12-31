using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Arc.Loader;

namespace Arc.Host;

internal sealed class GameLaunch
{
    private const string ClientAssembly = "ConsolesForever";
    private const string ServerAssembly = "ConsolesForeverServer";
    private const string CommonAssembly = "ConsolesForever.Common";

    public const string StartupLog = "logs/arcloader.log";

    public string GameDir { get; init; }
    public string LoaderDir { get; init; } = AppContext.BaseDirectory;
    public string BundledDir { get; init; }
    public string ModsDir { get; init; }
    public List<string> Mods { get; init; } = new List<string>();
    public bool Server { get; init; }
    public bool Check { get; init; }
    public string Platform { get; init; } = "pc";
    public string Dump { get; init; }
    public string ProjectFolder { get; init; }
    public List<string> GameArgs { get; init; }
    public Action<string, int, int> Progress { get; init; }

    private static Type EntrypointType(string key)
    {
        if (key == "main")
            return typeof(IModInitializer);
        if (key == "client")
            return typeof(IClientModInitializer);
        if (key == "server")
            return typeof(IDedicatedServerModInitializer);
        return null;
    }

    private string AbsentAssembly => Server ? ClientAssembly : ServerAssembly;
    private string EntryAssembly => Server ? ServerAssembly : ClientAssembly;

    public int Run(LaunchDiagnostics diagnostics)
    {
        int code = TryPrepare(diagnostics, out GameContext context);
        if (Check)
            return code;
        if (code == 0)
            return StartGame(context);
        diagnostics.SaveLog(Path.GetFullPath(StartupLog));
        return code;
    }

    public int TryPrepare(LaunchDiagnostics diagnostics, out GameContext context)
    {
        context = null;
        try
        {
            return Prepare(diagnostics, out context);
        }
        catch (Arc.Metadata.MetadataException error)
        {
            diagnostics.Error("ARC017", error.Message, "Check the format of the supplied assemblies.");
            return 3;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            diagnostics.Error("ARC004", error.Message, "Check the game and mod paths and their permissions.");
            return 2;
        }
    }

    private int Prepare(LaunchDiagnostics diagnostics, out GameContext context)
    {
        context = null;
        string gameDir = Path.GetFullPath(GameDir);
        string modsDir = ModsDir;
        if (Check && modsDir != null && !Directory.Exists(modsDir))
        {
            diagnostics.Error("ARC004", "Mods folder not found: " + modsDir, "Pass an existing Mods folder.");
            return 2;
        }

        if (modsDir == null)
            modsDir = Path.Combine(Directory.GetCurrentDirectory(), "mods");
        modsDir = Path.GetFullPath(modsDir).Replace('\\', '/');
        string[] names = { CommonAssembly, "ConsolesForever.Server", "ConsolesForever.Platform.Pc", EntryAssembly };
        byte[][] games = new byte[names.Length][];
        for (int i = 0; i < names.Length; ++i)
        {
            string path = Path.Combine(gameDir, names[i] + ".dll");
            if (!File.Exists(path))
            {
                diagnostics.Error("ARC004", path + " was not found",
                    "Use a complete game folder for the selected side.");
                return 2;
            }

            games[i] = File.ReadAllBytes(path);
        }

        string installation = Server ? null : Environment.GetEnvironmentVariable("ARC_INSTALLATION_ID");
        if (!string.IsNullOrEmpty(installation) && !Manifest.ValidId(installation))
        {
            diagnostics.Error("ARC004", "Invalid ARC_INSTALLATION_ID.",
                "Use up to 64 lowercase letters, digits, underscores or dashes.");
            return 2;
        }

        ModLoader.InstallationId = installation;
        string runDir = Directory.GetCurrentDirectory();
        ModLoader.SetEnvironment(Server ? EnvType.Server : EnvType.Client);
        ModLoader.SetPlatform(Platform);
        ModLoader.IsDevelopment = Mods.Count != 0;
        ModLoader.SetPaths(runDir.Replace('\\', '/'), Path.Combine(runDir, "config").Replace('\\', '/'));

        string loaderPath = Path.Combine(LoaderDir, "builtin", "Arc.Game.dll");
        if (!File.Exists(loaderPath))
        {
            diagnostics.Error("ARC004", "Missing " + loaderPath, "Restore the complete loader folder.");
            return 2;
        }

        Progress?.Invoke("scan", 0, 1);
        List<string> scanErrors = new List<string>();
        List<ModEntry> found = Discovery.ReadMods(new DiskFiles(), Mods, scanErrors);
        if (Mods.Count == 0 || !Check)
        {
            new ModsFolder(modsDir).AddPackages(scanErrors);
            found.AddRange(Discovery.Scan(new DiskFiles(), modsDir, scanErrors));
        }

        TargetBuild build;
        try
        {
            build = TargetBuild.Read(games[Array.IndexOf(names, CommonAssembly)]);
        }
        catch (BadImageFormatException ex)
        {
            diagnostics.Error("ARC004", "Cannot read " + CommonAssembly + ".dll in " + gameDir + ". " + ex.Message,
                "Restore the complete game folder.");
            return 2;
        }

        List<ModEntry> builtIn = BuiltInMods.Create(ArcVersion.Value, build.GameVersion,
            Path.GetDirectoryName(loaderPath).Replace('\\', '/'), Path.GetFileName(loaderPath),
            File.ReadAllBytes(loaderPath));
        if (BundledDir != null)
            builtIn.AddRange(Discovery.ScanBundled(new DiskFiles(), BundledDir, scanErrors, true));
        LoadPlan plan = Planner.Plan(builtIn, found, Platform, scanErrors, Server, build.GameId,
            Mods.Count == 0 || !Check ? Discovery.ReadDisabled(new DiskFiles(), modsDir) : null);
        diagnostics.ReportPlan(plan, found, build.GameId);
        if (!plan.Ok)
            return 3;

        if (Mods.Count != 0 && !plan.Mods.Contains(found[0]))
        {
            diagnostics.Error("ARC019", found[0].Manifest.Id + " is excluded from this side",
                "Check the mod on its declared side.", found[0].Manifest.Id);
            return 3;
        }

        Progress?.Invoke("scan", 1, 1);
        ModAssemblies assemblies;
        WeaveSetResult woven;
        DateTime started;
        try
        {
            assemblies = new ModAssemblies(gameDir, plan.Mods, AbsentAssembly);
            started = DateTime.UtcNow;
            Progress?.Invoke("weave", 0, games.Length);
            int finished = 0;
            woven = Pipeline.WeaveSet(names, games, plan, new[] { AbsentAssembly }, assemblies.Libraries(),
                (game, result) =>
                {
                    if (diagnostics.HasReport)
                        diagnostics.RecordHooks(game, result);
                    Progress?.Invoke("weave", ++finished, games.Length);
                });
        }
        catch (LoadException error)
        {
            diagnostics.Error("ARC017", error.Message, "Check assembly names, versions and helper DLLs.");
            return 3;
        }

        if (!woven.Ok)
        {
            for (int i = 0; i < woven.Errors.Count; ++i)
                diagnostics.Error("ARC014", woven.Errors[i], "Check the target method and supported game build.");
            return 4;
        }

        double ms = (DateTime.UtcNow - started).TotalMilliseconds;
        Progress?.Invoke("load", 0, 1);
        context = CreateContext(gameDir, woven);
        assemblies.Register(context);
        if (!assemblies.CheckGame(context, names, diagnostics))
            return 4;
        var references = new SideReferences(AbsentAssembly, diagnostics, assemblies.Managed, context);
        foreach (var injection in woven.Injections)
        {
            if (injection.MatchCount > 0 &&
                !references.Validate(injection.Mod.Id, injection.Mod.Module, injection.Handler))
                return 4;
        }

        if (Check)
            diagnostics.ReportMatches(woven.Injections);
        Log.Info("arcloader", "wove " + woven.Injections.Count + " injections into " + woven.ChangedMethodCount +
                              " methods in " + ms.ToString("0") + " ms, "
                              + woven.Unused.Count + " unused hooks left out");
        if (!Check)
            CrashSection.Add(context, plan, assemblies, woven.Injections);
        int code = RegisterMods(plan, assemblies, context, diagnostics, references);
        if (code != 0)
            return code;
        if (ProjectFolder != null && Mods.Count != 0)
            WatchProject(found[0].Manifest, assemblies, context);
        Progress?.Invoke("load", 1, 1);
        return 0;
    }

    private void WatchProject(Manifest project, ModAssemblies assemblies, GameContext context)
    {
        string folder = Path.GetFullPath(ProjectFolder);
        GameRestart.WatchedFile = Path.Combine(folder, "arc.mod.json");
        ProjectFiles.Watch(folder, ModLoader.Find(project.Id));
        if (!string.IsNullOrEmpty(project.Assembly))
            CodeUpdates.Track(context.LoadFromAssemblyName(assemblies.Identity(project.Id)));
    }

    private GameContext CreateContext(string gameDir, WeaveSetResult woven)
    {
        if (Dump != null)
            Directory.CreateDirectory(Dump);

        GameContext context = new GameContext(gameDir);
        for (int i = 0; i < woven.Assemblies.Count; ++i)
        {
            WovenAssembly a = woven.Assemblies[i];
            if (!a.Changed)
                continue;
            context.AddImage(a.Name, a.Image);
            if (Dump != null)
                File.WriteAllBytes(Path.Combine(Dump, a.Name + ".dll"), a.Image);
        }

        return context;
    }

    private int RegisterMods(LoadPlan plan, ModAssemblies assemblies, GameContext context,
        LaunchDiagnostics diagnostics, SideReferences references)
    {
        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            ModEntry e = plan.Mods[i];
            Manifest m = e.Manifest;
            ModLoader.Register(m.Id, m.Name, m.Version, m.Description, e.Folder, Person.Encode(m.Authors), m.Icon,
                ModDependency.Encode(m.Depends));
            ModLoader.SetDetails(m.Id, Person.Encode(m.Contributors), e.Parent?.Manifest.Id, m.License, m.ContactText(),
                m.Custom);
            if (e.OlderGameVersion != null)
                ModLoader.SetOlderGame(m.Id, e.OlderGameVersion);
            for (int p = 0; p < m.Provides.Count; ++p)
                ModLoader.Provide(m.Id, m.Provides[p]);
        }

        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            Manifest manifest = plan.Mods[i].Manifest;
            Assembly assembly = null;
            for (int p = 0; p < manifest.Entrypoints.Count; ++p)
            {
                string key = manifest.Entrypoints[p].Key;
                if (key == (Server ? "client" : "server"))
                    continue;
                string className = manifest.Entrypoints[p].Value;
                try
                {
                    assembly ??= context.LoadFromAssemblyName(assemblies.Identity(manifest.Id));
                    Type type = assembly.GetType(className, true);
                    Type expected = EntrypointType(key);
                    if (expected != null && !expected.IsAssignableFrom(type))
                        throw new LoadException("must implement " + expected.FullName);
                    if (type.IsAbstract || type.ContainsGenericParameters ||
                        type.GetConstructor(Type.EmptyTypes) == null)
                        throw new LoadException("must be a concrete class with a public parameterless constructor");
                    if (!references.ValidateEntrypoint(manifest.Id, type, expected))
                        return 5;
                    if (!Check)
                        ModLoader.AddEntrypoint(manifest.Id, key, Activator.CreateInstance(type));
                }
                catch (Exception error)
                {
                    string side = Server ? "server" : "client";
                    diagnostics.Error("ARC012", manifest.Version + " (" + side + ", " + key + " entrypoint " +
                                                className + "): " + error.GetBaseException().Message,
                        NativeLibraries.Remedy(error) ?? "Check the entrypoint class, interface and constructor.",
                        manifest.Id);
                    if (!Check)
                        diagnostics.Print(error.ToString());
                    return 5;
                }
            }
        }

        return 0;
    }

    private int StartGame(GameContext context)
    {
        Assembly entry = context.LoadFromAssemblyName(new AssemblyName(EntryAssembly));
        MethodInfo main = entry.EntryPoint;
        object result;
        try
        {
            result = main.Invoke(null, main.GetParameters().Length == 0 ? null : new object[] { GameArgs.ToArray() });
        }
        catch (TargetInvocationException e) when (e.InnerException is ModInitializationException failure)
        {
            string remedy = NativeLibraries.Remedy(failure);
            if (remedy != null)
                Console.Error.WriteLine("ArcLoader : error ARC024: " + remedy);
            CrashSection.Write(failure);
            return 5;
        }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }

        return result is int code ? code : 0;
    }
}
