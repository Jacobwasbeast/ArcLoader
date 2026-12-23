using System;
using System.Collections.Generic;
using System.IO;
using Arc;
using Arc.Loader;

namespace Arc.Host;

public static class Program
{
    private static void Usage()
    {
        Console.Error.WriteLine("       ArcLoader --compare-api <released mod folder> <candidate mod folder>");
        Console.Error.WriteLine(
            "usage: ArcLoader --game <folder> [--server] [--mods <folder>] [--dump <folder>] [-- game arguments]");
        Console.Error.WriteLine(
            "       ArcLoader --check --game <folder> [--server] (--mods <folder> | --mod <built mod folder> [--mod <dependency folder>]) [--report <file>]");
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

    private sealed class ConsoleSink : ILogSink
    {
        public void Write(string line)
        {
            Console.WriteLine(line);
        }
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
        string report = null;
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
            else if (a == "--report" && i + 1 < args.Length)
                report = args[++i];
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
                server || check || report != null || gameArgs.Count != 0)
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

        bool explicitMods = mods.Count > 0;
        bool oneModSource = explicitMods ^ (modsDir != null);
        if (compiler != null || (!check && (explicitMods || report != null)) ||
            (check && (!oneModSource || bundled != null || bundledMods != null || gameArgs.Count != 0)))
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

        var diagnostics = new LaunchDiagnostics(report);
        var launch = new DesktopLaunch
        {
            GameDir = gameDir,
            ModsDir = modsDir,
            Mods = mods,
            Server = server,
            Check = check,
            Dump = dump,
            GameArgs = gameArgs
        };
        return diagnostics.Finish(launch.Run(diagnostics), server);
    }
}
