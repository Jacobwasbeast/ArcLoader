using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Arc;
using Arc.Loader;
using Arc.Mixin;

namespace Arc.Host;

public static class Program
{
    private static readonly string[] sClientAssemblies = { "ConsolesForever.Common", "ConsolesForever.Server", "ConsolesForever.Platform.Pc", "ConsolesForever" };
    private static readonly string[] sServerAssemblies = { "ConsolesForever.Common", "ConsolesForever.Server", "ConsolesForever.Platform.Pc", "ConsolesForeverServer" };
    private static readonly string[] sBundledAliases = { "ConsolesForever.Common", "ConsolesForever.Server", "ConsolesForever", "ConsolesForever.Platform.WiiU", "Arc.Runtime", "Arc.Game" };

    private static void Usage()
    {
        Console.Error.WriteLine("usage: ArcLoader --game <folder> [--server] [--mods <folder>] [--dump <folder>] [-- game arguments]");
        Console.Error.WriteLine("       ArcLoader --bundled <game assembly with Arc inside> [--bundled-mods <folder>] [--mods <folder>] [--dump <file>]");
    }

    public const string LoaderIcon = "assets/arcloader/icon.png";

    private static Manifest LoaderManifest(string assembly)
    {
        return new Manifest { Id = "arcloader", Name = "ArcLoader", Version = ArcVersion.Value, Description = "The Arc mod loader", Assembly = assembly, Icon = LoaderIcon };
    }

    private static void ReportPlan(LoadPlan plan)
    {
        for (int i = 0; i < plan.Warnings.Count; ++i)
            Console.Error.WriteLine("arc: " + plan.Warnings[i]);
        for (int i = 0; i < plan.Errors.Count; ++i)
            Console.Error.WriteLine("arc: " + plan.Errors[i]);
    }

    private static int WeaveBundled(string gamePath, string bundledDir, string modsDir, string dump)
    {
        if (modsDir == null)
            modsDir = Path.Combine(Directory.GetCurrentDirectory(), "mods");
        modsDir = Path.GetFullPath(modsDir).Replace('\\', '/');
        byte[] game = File.ReadAllBytes(gamePath);
        List<string> scanErrors = new List<string>();
        List<ModEntry> builtIn = new List<ModEntry> { new ModEntry { Manifest = LoaderManifest(null), Folder = "builtin", BuiltIn = true } };
        List<string> aliases = new List<string>(sBundledAliases);
        if (bundledDir != null)
        {
            List<ModEntry> bundled = Discovery.ScanBundled(new DiskFiles(), Path.GetFullPath(bundledDir).Replace('\\', '/'), scanErrors);
            for (int i = 0; i < bundled.Count; ++i)
            {
                builtIn.Add(bundled[i]);
                if (bundled[i].Manifest.Assembly != null)
                    aliases.Add(Path.GetFileNameWithoutExtension(bundled[i].Manifest.Assembly));
            }
        }
        List<ModEntry> found = Discovery.Scan(new DiskFiles(), modsDir, scanErrors);
        LoadPlan plan = Planner.Plan(builtIn, found, "wiiu", scanErrors);
        ReportPlan(plan);
        if (!plan.Ok)
            return 3;
        List<byte[]> modImages = new List<byte[]>();
        WeaveResult woven = Pipeline.WeaveBundled(Path.GetFileNameWithoutExtension(gamePath), game, aliases.ToArray(), plan, modImages,
                                                  "/vol/external01/wiiu/ConsolesForever", "/vol/external01/wiiu/ConsolesForever/config");
        for (int i = 0; i < woven.Errors.Count; ++i)
            Console.Error.WriteLine("arc: " + woven.Errors[i]);
        if (!woven.Ok)
            return 4;
        Console.WriteLine("wove " + woven.Injections.Count + " injections into " + woven.ChangedMethods.Count + " methods for " + plan.Mods.Count + " mods, "
                          + woven.Unused.Count + " unused hooks left out");
        Arc.Metadata.Module named = new Arc.Metadata.Module(Arc.Metadata.Image.Read(gamePath, game));
        for (int i = 0; i < woven.ChangedMethods.Count; ++i)
            Console.WriteLine("  changed 0x" + (0x06000000u | woven.ChangedMethods[i]).ToString("x8") + " " + named.MethodKey(woven.ChangedMethods[i]));
        if (dump != null)
        {
            File.WriteAllBytes(dump, woven.Image);
            List<string> changed = new List<string>();
            for (int i = 0; i < woven.ChangedMethods.Count; ++i)
                changed.Add(woven.ChangedMethods[i].ToString());
            File.WriteAllLines(dump + ".changed", changed);
            for (int i = 0; i < modImages.Count; ++i)
                File.WriteAllBytes(dump + ".mod" + i, modImages[i]);
        }
        return 0;
    }

    private sealed class ConsoleSink : ILogSink
    {
        public void Write(string line)
        {
            Console.WriteLine(line);
        }
    }

    private static Type EntrypointType(string key)
    {
        if (key == "main")
            return typeof(ModInitializer);
        if (key == "client")
            return typeof(ClientModInitializer);
        if (key == "server")
            return typeof(DedicatedServerModInitializer);
        return null;
    }

    public static int Main(string[] args)
    {
        ModLoader.SetLog(new ConsoleSink());
        string gameDir = null;
        string modsDir = null;
        string dump = null;
        string bundled = null;
        string bundledMods = null;
        bool server = false;
        List<string> gameArgs = new List<string>();
        for (int i = 0; i < args.Length; ++i)
        {
            string a = args[i];
            if (a == "--")
            {
                for (++i; i < args.Length; ++i)
                    gameArgs.Add(args[i]);
                break;
            }
            if (a == "--game" && i + 1 < args.Length)
                gameDir = args[++i];
            else if (a == "--mods" && i + 1 < args.Length)
                modsDir = args[++i];
            else if (a == "--dump" && i + 1 < args.Length)
                dump = args[++i];
            else if (a == "--bundled" && i + 1 < args.Length)
                bundled = args[++i];
            else if (a == "--bundled-mods" && i + 1 < args.Length)
                bundledMods = args[++i];
            else if (a == "--server")
                server = true;
            else
            {
                Usage();
                return 2;
            }
        }
        if (bundled != null)
            return WeaveBundled(bundled, bundledMods, modsDir, dump);
        if (gameDir == null)
        {
            Usage();
            return 2;
        }
        gameDir = Path.GetFullPath(gameDir);
        if (modsDir == null)
            modsDir = Path.Combine(Directory.GetCurrentDirectory(), "mods");
        modsDir = Path.GetFullPath(modsDir).Replace('\\', '/');
        string[] names = server ? sServerAssemblies : sClientAssemblies;
        byte[][] games = new byte[names.Length][];
        for (int i = 0; i < names.Length; ++i)
        {
            string path = Path.Combine(gameDir, names[i] + ".dll");
            if (!File.Exists(path))
            {
                Console.Error.WriteLine("arc: " + path + " was not found");
                return 2;
            }
            games[i] = File.ReadAllBytes(path);
        }

        string runDir = Directory.GetCurrentDirectory();
        ModLoader.SetEnvironment(server ? EnvType.SERVER : EnvType.CLIENT);
        ModLoader.SetPaths(runDir.Replace('\\', '/'), Path.Combine(runDir, "config").Replace('\\', '/'));

        string loaderPath = Path.Combine(AppContext.BaseDirectory, "builtin", "Arc.Game.dll");
        List<ModEntry> builtIn = new List<ModEntry>
        {
            new ModEntry { Manifest = LoaderManifest("Arc.Game.dll"), Folder = Path.GetDirectoryName(loaderPath).Replace('\\', '/'), Assembly = File.ReadAllBytes(loaderPath), BuiltIn = true },
        };
        List<string> scanErrors = new List<string>();
        List<ModEntry> found = Discovery.Scan(new DiskFiles(), modsDir, scanErrors);
        LoadPlan plan = Planner.Plan(builtIn, found, "pc", scanErrors, server);
        ReportPlan(plan);
        if (!plan.Ok)
            return 3;

        DateTime started = DateTime.UtcNow;
        WeaveSetResult woven = Pipeline.WeaveSet(names, games, plan, new[] { server ? "ConsolesForever" : "ConsolesForeverServer" });
        if (!woven.Ok)
        {
            for (int i = 0; i < woven.Errors.Count; ++i)
                Console.Error.WriteLine("arc: " + woven.Errors[i]);
            return 4;
        }
        double ms = (DateTime.UtcNow - started).TotalMilliseconds;
        Log.Info("arcloader", "wove " + woven.Injections.Count + " injections into " + woven.ChangedMethodCount + " methods in " + ms.ToString("0") + " ms, "
                              + woven.Unused.Count + " unused hooks left out");
        if (dump != null)
            Directory.CreateDirectory(dump);

        GameContext context = new GameContext(gameDir);
        for (int i = 0; i < woven.Assemblies.Count; ++i)
        {
            WovenAssembly a = woven.Assemblies[i];
            if (!a.Changed)
                continue;
            context.AddImage(a.Name, a.Image);
            if (dump != null)
                File.WriteAllBytes(Path.Combine(dump, a.Name + ".dll"), a.Image);
        }
        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            ModEntry e = plan.Mods[i];
            if (e.Assembly != null)
                context.AddFile(Path.GetFileNameWithoutExtension(e.Manifest.Assembly), Path.Combine(e.Folder, e.Manifest.Assembly));
        }

        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            ModEntry e = plan.Mods[i];
            Manifest m = e.Manifest;
            ModLoader.Register(m.Id, m.Name, m.Version, m.Description, e.Folder, string.Join("\n", m.Authors), m.Icon, ModDependency.Encode(m.Depends));
            if (m.Entrypoints.Count == 0)
                continue;
            Assembly asm = context.LoadFromAssemblyName(new AssemblyName(Path.GetFileNameWithoutExtension(m.Assembly)));
            for (int p = 0; p < m.Entrypoints.Count; ++p)
            {
                string key = m.Entrypoints[p].Key;
                Type type = asm.GetType(m.Entrypoints[p].Value, false);
                Type expected = EntrypointType(key);
                if (type == null || type.IsAbstract || (expected != null && !expected.IsAssignableFrom(type)))
                {
                    Console.Error.WriteLine("arc: " + m.Id + ": " + key + " entrypoint " + m.Entrypoints[p].Value + " is not a class implementing "
                                            + (expected != null ? expected.FullName : "its entrypoint type"));
                    return 5;
                }
                ModLoader.AddEntrypoint(m.Id, key, Activator.CreateInstance(type));
            }
        }

        Assembly entry = context.LoadFromAssemblyName(new AssemblyName(names[names.Length - 1]));
        MethodInfo main = entry.EntryPoint;
        object result;
        try
        {
            result = main.Invoke(null, main.GetParameters().Length == 0 ? null : new object[] { gameArgs.ToArray() });
        }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
        return result is int code ? code : 0;
    }
}
