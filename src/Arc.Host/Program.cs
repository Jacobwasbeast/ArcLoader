using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Arc;
using Arc.Loader;

namespace Arc.Host;

public static class Program
{
    private static readonly string[] s_clientAssemblies =
    {
        "ConsolesForever.Common", "ConsolesForever.Server", "ConsolesForever.Platform.Pc", "ConsolesForever"
    };

    private static readonly string[] s_serverAssemblies =
    {
        "ConsolesForever.Common", "ConsolesForever.Server", "ConsolesForever.Platform.Pc", "ConsolesForeverServer"
    };

    private static void Usage()
    {
        Console.Error.WriteLine("       ArcLoader --compare-api <released mod folder> <candidate mod folder>");
        Console.Error.WriteLine(
            "usage: ArcLoader --game <folder> [--server] [--mods <folder>] [--dump <folder>] [-- game arguments]");
        Console.Error.WriteLine(
            "       ArcLoader --check --game <folder> [--server] --mod <built mod folder> [--mod <dependency folder>]");
        Console.Error.WriteLine(
            "       ArcLoader --check-wiiu <arc folder> --mod <built mod folder> [--mod <dependency folder>] [--c1host <executable>]");
        Console.Error.WriteLine(
            "       ArcLoader --bundled <game assembly with Arc inside> [--bundled-mods <folder>] [--mods <folder>] [--dump <file>]");
    }

    public const string LoaderIcon = "assets/arcloader/icon.png";

    internal static Manifest LoaderManifest(string assembly, string version = ArcVersion.Value)
    {
        return new Manifest
        {
            Id = "arcloader",
            Name = "ArcLoader",
            Version = version,
            Description = "The Arc mod loader",
            Assembly = assembly,
            Icon = LoaderIcon
        };
    }

    internal static void ReportMatches(List<Arc.Mixin.Injection> injections)
    {
        foreach (Arc.Mixin.Injection injection in injections)
        {
            if (injection.ExpectedMatches < 0 || injection.ExpectedMatches == injection.MatchCount)
                continue;
            Console.Error.WriteLine("ArcLoader : warning ARC013: " + injection.Where + " targeting " +
                                    injection.TargetType + "::" + injection.Method + " expected " + injection.ExpectedMatches +
                                    " matches, found " + injection.MatchCount);
        }
    }

    internal static void ReportPlan(LoadPlan plan)
    {
        for (int i = 0; i < plan.Warnings.Count; ++i)
            Console.Error.WriteLine("ArcLoader : warning ARC010: " + plan.Warnings[i]);
        for (int i = 0; i < plan.Errors.Count; ++i)
            Console.Error.WriteLine("ArcLoader : error ARC011: " + plan.Errors[i]);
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
            return typeof(IModInitializer);
        if (key == "client")
            return typeof(IClientModInitializer);
        if (key == "server")
            return typeof(IDedicatedServerModInitializer);
        return null;
    }

    public static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--compare-api")
            return ApiComparison.Run(args[1], args[2]);

        ModLoader.SetLog(new ConsoleSink());
        string gameDir = null;
        string modsDir = null;
        string dump = null;
        string bundled = null;
        string bundledMods = null;
        string target = null;
        string compiler = null;
        List<string> mods = new List<string>();
        bool server = false;
        bool check = false;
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
            else if (a == "--check-wiiu" && i + 1 < args.Length)
                target = args[++i];
            else if (a == "--c1host" && i + 1 < args.Length)
                compiler = args[++i];
            else if (a == "--mod" && i + 1 < args.Length)
                mods.Add(args[++i]);
            else if (a == "--check")
                check = true;
            else if (a == "--server")
                server = true;
            else
            {
                Usage();
                return 2;
            }
        }

        if (target != null)
        {
            if (gameDir != null || modsDir != null || dump != null || bundled != null || bundledMods != null ||
                server || check || gameArgs.Count != 0)
            {
                Usage();
                return 2;
            }

            try
            {
                return WiiUTarget.Check(target, mods, compiler);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or LoadException
                                           or BadImageFormatException or System.ComponentModel.Win32Exception)
            {
                Console.Error.WriteLine("Wii U : error ARC003: " + ex.Message);
                return 2;
            }
        }

        if (compiler != null || (mods.Count != 0 && !check) || (check && (bundled != null || bundledMods != null ||
                                                                          gameArgs.Count != 0 || mods.Count == 0 ||
                                                                          modsDir != null)))
        {
            Usage();
            return 2;
        }

        if (bundled != null)
            return WiiUTarget.Weave(bundled, bundledMods, modsDir, dump);
        if (gameDir == null)
        {
            Usage();
            return 2;
        }

        gameDir = Path.GetFullPath(gameDir);
        if (modsDir == null)
            modsDir = Path.Combine(Directory.GetCurrentDirectory(), "mods");
        modsDir = Path.GetFullPath(modsDir).Replace('\\', '/');
        string[] names = server ? s_serverAssemblies : s_clientAssemblies;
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
        ModLoader.SetEnvironment(server ? EnvType.Server : EnvType.Client);
        ModLoader.SetPaths(runDir.Replace('\\', '/'), Path.Combine(runDir, "config").Replace('\\', '/'));

        string loaderPath = Path.Combine(AppContext.BaseDirectory, "builtin", "Arc.Game.dll");
        if (!File.Exists(loaderPath))
        {
            Console.Error.WriteLine("ArcLoader : error ARC004: Missing " + loaderPath + ". Restore the complete loader folder.");
            return 2;
        }
        List<ModEntry> builtIn = new List<ModEntry>
        {
            new ModEntry
            {
                Manifest = LoaderManifest("Arc.Game.dll"),
                Folder = Path.GetDirectoryName(loaderPath).Replace('\\', '/'),
                Assembly = File.ReadAllBytes(loaderPath),
                BuiltIn = true
            },
        };
        List<string> scanErrors = new List<string>();
        List<ModEntry> found = check
            ? Discovery.ReadMods(new DiskFiles(), mods, scanErrors)
            : Discovery.Scan(new DiskFiles(), modsDir, scanErrors);
        TargetBuild build;
        try
        {
            build = TargetBuild.Read(games[Array.IndexOf(names, "ConsolesForever.Common")]);
        }
        catch (BadImageFormatException ex)
        {
            Console.Error.WriteLine("ArcLoader : error ARC004: Cannot read ConsolesForever.Common.dll in " +
                                    gameDir + ". " + ex.Message);
            return 2;
        }
        LoadPlan plan = Planner.Plan(builtIn, found, "pc", scanErrors, server, build.GameId);
        ReportPlan(plan);
        if (!plan.Ok)
            return 3;

        if (check && !plan.Mods.Contains(found[0]))
        {
            Console.Error.WriteLine("arc: " + found[0].Manifest.Id + " is excluded from this side");
            return 3;
        }

        string absentSide = server ? "ConsolesForever" : "ConsolesForeverServer";
        ModAssemblies assemblies;
        try
        {
            assemblies = new ModAssemblies(gameDir, plan.Mods, absentSide);
        }
        catch (Exception ex) when (ex is LoadException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ArcLoader : error ARC017: " + ex.Message);
            return 3;
        }

        DateTime started = DateTime.UtcNow;
        WeaveSetResult woven;
        try
        {
            woven = Pipeline.WeaveSet(names, games, plan, new[] { absentSide });
        }
        catch (Arc.Metadata.MetadataException error)
        {
            Console.Error.WriteLine("ArcLoader : error ARC017: " + error.Message);
            return 3;
        }

        if (!woven.Ok)
        {
            for (int i = 0; i < woven.Errors.Count; ++i)
                Console.Error.WriteLine("ArcLoader : error ARC014: " + woven.Errors[i]);
            return 4;
        }

        if (check)
            ReportMatches(woven.Injections);
        double ms = (DateTime.UtcNow - started).TotalMilliseconds;
        Log.Info("arcloader", "wove " + woven.Injections.Count + " injections into " + woven.ChangedMethodCount +
                              " methods in " + ms.ToString("0") + " ms, "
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

        assemblies.Register(context);
        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            ModEntry e = plan.Mods[i];
            Manifest m = e.Manifest;
            ModLoader.Register(m.Id, m.Name, m.Version, m.Description, e.Folder, string.Join("\n", m.Authors), m.Icon,
                ModDependency.Encode(m.Depends));
        }

        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            Manifest manifest = plan.Mods[i].Manifest;
            Assembly assembly = null;
            for (int p = 0; p < manifest.Entrypoints.Count; ++p)
            {
                string key = manifest.Entrypoints[p].Key;
                if (key == (server ? "client" : "server"))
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
                    if (!check)
                        ModLoader.AddEntrypoint(manifest.Id, key, Activator.CreateInstance(type));
                }
                catch (Exception error)
                {
                    string side = server ? "server" : "client";
                    Console.Error.WriteLine(manifest.Id + " : error ARC012: " + manifest.Version + " (" + side + ", " +
                                            key
                                            + " entrypoint " + className + "): " + error.GetBaseException().Message);
                    if (!check)
                        Console.Error.WriteLine(error);
                    return 5;
                }
            }
        }

        if (check)
            return 0;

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
