using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Arc;
using Arc.Loader;

namespace Arc.Host;

public static class Program
{
    private static void Usage()
    {
        Console.Error.WriteLine(
            "usage: ArcLoader --game <folder> [--server] [--mods <folder>] [--mod <built mod folder>] " +
            "[--project <mod project folder>] [--device <wiiu|switch2>] [--wait-for-debugger] [--dump <folder>] [-- game arguments]");
        Console.Error.WriteLine(
            "       ArcLoader --check --game <folder> [--server] (--mods <folder> | --mod <built mod folder> [--mod <dependency folder>]) [--report <file>]");
        Console.Error.WriteLine(
            "       ArcLoader --check-project --game <folder> --mod <output> [--mod <dependency>] [--api <folder>] [--server] [--console <wiiu|switch2> <game file>] [--c1host <executable>]");
        Console.Error.WriteLine(
            "       ArcLoader --check-server --game <server folder> --mod <output> [--mod <dependency>] [--api <folder>]");
        Console.Error.WriteLine(
            "       ArcLoader --check-console <wiiu|switch2> <game file> --mod <built mod folder> [--mod <dependency folder>] [--c1host <executable>] [--report <file>]");
        Console.Error.WriteLine("       ArcLoader --export-console <wiiu|switch2> <game file> <output folder>");
        Console.Error.WriteLine("       ArcLoader --package <built mod folder> <output folder>");
        Console.Error.WriteLine(
            "       ArcLoader --include <built mod folder> [<library mod folder> | --library <file> <version>]...");
        Console.Error.WriteLine("       ArcLoader --list-calls <built mod folder>...");
        Console.Error.WriteLine("       ArcLoader --list <mods folder> <game folder> [--server]");
        Console.Error.WriteLine("       ArcLoader --disable <mods folder> <mod id>");
        Console.Error.WriteLine("       ArcLoader --enable <mods folder> <mod id>");
        Console.Error.WriteLine("       ArcLoader --export-set <mods folder> <file> [<config folder>]");
        Console.Error.WriteLine("       ArcLoader --check-set <mods folder> <file> [<config folder>]");
        Console.Error.WriteLine("       ArcLoader --compare-hooks <previous report> <current report>");
        Console.Error.WriteLine("       ArcLoader --compare-api <released mod folder> <candidate mod folder>");
        Console.Error.WriteLine(
            "       ArcLoader --bundled <game assembly with Arc inside> [--bundled-mods <folder>] [--mods <folder>] [--dump <file>]");
    }

    private static void PrintProgress(string stage, int done, int total)
    {
        Console.WriteLine("@progress " + stage + " " + done + " " + total);
    }

    private static void WaitForDebugger()
    {
        Console.WriteLine("Attach a debugger to process " + Environment.ProcessId + " to continue.");
        while (!Debugger.IsAttached)
            Thread.Sleep(100);
    }

    private static int? ManageMods(string[] args)
    {
        string option = args.Length == 4 ? args[3] : null;
        switch (args[0])
        {
            case "--list" when option is null or "--server":
                return InstalledMods.List(args[1], args[2], option != null);
            case "--disable" when option == null:
                return InstalledMods.SetEnabled(args[1], args[2], false);
            case "--enable" when option == null:
                return InstalledMods.SetEnabled(args[1], args[2], true);
            case "--export-set":
                return ModSet.Export(args[1], args[2], option);
            case "--check-set":
                return ModSet.Check(args[1], args[2], option);
            default:
                return null;
        }
    }

    public static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--compare-hooks")
            return HookComparison.Run(args[1], args[2]);
        if (args.Length == 3 && args[0] == "--compare-api")
            return ApiComparison.Run(args[1], args[2]);
        if (args.Length == 3 && args[0] == "--package")
            return ModPackage.Run(args[1], args[2]);
        if (args.Length == 3 && args[0] == GameRestart.Option)
            return GameRestart.Signal(args[1], args[2]);
        if (args.Length >= 2 && args[0] == "--include")
            return IncludedMods.Run(args[1], args[2..]);
        if (args.Length >= 2 && args[0] == "--list-calls")
            return TestedCalls.List(args[1..]);
        if (args.Length == 4 && args[0] == "--export-console" && ConsoleDevice.Find(args[1]) is ConsoleDevice exported)
            return ConsoleTarget.Export(exported, args[2], args[3]);
        if (args.Length >= 3 && args.Length <= 4 && ManageMods(args) is int managed)
            return managed;

        ModLoader.SetLog(new ConsoleSink());
        string gameDir = null;
        string modsDir = null;
        string dump = null;
        string bundled = null;
        string bundledMods = null;
        string report = null;
        ConsoleDevice checkedConsole = null;
        ConsoleDevice playedConsole = null;
        var consoleGames = new Dictionary<string, string>();
        string compiler = null;
        string api = null;
        string projectFolder = null;
        bool project = false;
        bool projectServer = false;
        List<string> mods = new List<string>();
        bool server = false;
        bool check = false;
        bool debug = false;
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
            else if (a is "--console" or "--check-console" && i + 2 < args.Length &&
                     ConsoleDevice.Find(args[i + 1]) is ConsoleDevice device)
            {
                consoleGames[device.Id] = args[i + 2];
                if (a == "--check-console")
                    checkedConsole = device;
                i += 2;
            }
            else if (a == "--device" && i + 1 < args.Length && ConsoleDevice.Find(args[i + 1]) is ConsoleDevice played)
            {
                playedConsole = played;
                ++i;
            }
            else if (a == "--c1host" && i + 1 < args.Length)
                compiler = args[++i];
            else if (a == "--mod" && i + 1 < args.Length)
                mods.Add(args[++i]);
            else if (a == "--report" && i + 1 < args.Length)
                report = args[++i];
            else if (a == "--project" && i + 1 < args.Length)
                projectFolder = args[++i];
            else if (a == "--check-project")
                project = true;
            else if (a == "--check-server")
                projectServer = true;
            else if (a == "--api" && i + 1 < args.Length)
                api = args[++i];
            else if (a == "--check")
                check = true;
            else if (a == "--wait-for-debugger")
                debug = true;
            else if (a == "--server")
                server = true;
            else
            {
                Usage();
                return 2;
            }
        }

        if (debug)
            WaitForDebugger();
        if (project || projectServer)
        {
            if (gameDir == null || mods.Count == 0 || check || modsDir != null || dump != null ||
                bundled != null || bundledMods != null || report != null || gameArgs.Count != 0)
            {
                Usage();
                return 2;
            }

            return projectServer
                ? ProjectCheck.RunServer(gameDir, mods, api)
                : ProjectCheck.Run(gameDir, mods, api, server, consoleGames, compiler);
        }

        if (api != null)
        {
            Usage();
            return 2;
        }

        if (consoleGames.Count != 0)
        {
            if (gameDir != null || modsDir != null || dump != null || bundled != null || bundledMods != null ||
                server || check || gameArgs.Count != 0 || consoleGames.Count != 1 ||
                checkedConsole == null)
            {
                Usage();
                return 2;
            }

            return ConsoleTarget.Check(checkedConsole, consoleGames[checkedConsole.Id], mods, compiler, report);
        }

        bool explicitMods = mods.Count > 0;
        bool oneModSource = explicitMods ^ (modsDir != null);
        if (compiler != null || (!check && report != null) || (bundled != null && explicitMods) ||
            (check && (!oneModSource || bundled != null || bundledMods != null || gameArgs.Count != 0)))
        {
            Usage();
            return 2;
        }

        if (bundled != null)
            return ConsoleTarget.Weave(ConsoleDevice.ForAssembly(bundled), bundled, bundledMods, modsDir, dump);
        if (gameDir == null)
        {
            Usage();
            return 2;
        }

        var diagnostics = new LaunchDiagnostics(report);
        var launch = new GameLaunch
        {
            GameDir = gameDir,
            ModsDir = modsDir,
            Mods = mods,
            Server = server,
            Check = check,
            Platform = playedConsole?.Id ?? "pc",
            Dump = dump,
            ProjectFolder = projectFolder,
            GameArgs = gameArgs,
            Progress = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ARC_PROGRESS")) ? null : PrintProgress
        };
        return diagnostics.Finish(launch.Run(diagnostics), server);
    }
}
