using System;
using System.Collections.Generic;
using System.IO;
using Arc.Loader;

namespace Arc.Host;

internal static class ProjectCheck
{
    public static int Run(string game, List<string> mods, string api, bool server,
        Dictionary<string, string> consoleGames, string compiler)
    {
        Manifest primary = ReadManifest(mods[0]);
        if (primary == null)
            return 3;

        if (!primary.RunsIn(server))
        {
            Console.Error.WriteLine("ArcLoader : error ARC019: Set ArcSide to " + primary.Environment +
                                    " to check " + primary.Id + ".");
            return 3;
        }

        bool desktop = primary.SupportsPlatform("pc");
        List<ConsoleDevice> consoles = new List<ConsoleDevice>();
        foreach (ConsoleDevice device in ConsoleDevice.All)
            if (!server && primary.SupportsPlatform(device.Id))
                consoles.Add(device);
        if (!desktop && consoles.Count == 0)
        {
            Console.Error.WriteLine("ArcLoader : error ARC011: No supported build target for " + primary.Id +
                                    ". Check platforms and ArcSide.");
            return 3;
        }

        List<ConsoleDevice> skipped = consoles.FindAll(device => !consoleGames.ContainsKey(device.Id));
        if (!desktop && skipped.Count == consoles.Count)
        {
            Console.Error.WriteLine("ArcLoader : error ARC003: " + SetGame(skipped) + " to check " + primary.Id + ".");
            return 2;
        }

        if (!ContentCheck.Run(mods[0]))
            return 3;
        ReportCalls(mods[0], consoles);

        if (desktop)
        {
            int result = CheckDesktop(game, mods, api, server);
            if (result != 0)
                return result;
        }

        foreach (ConsoleDevice device in consoles)
        {
            if (!consoleGames.TryGetValue(device.Id, out string console))
                continue;
            Console.WriteLine("Checking " + primary.Id + " for " + device.Name);
            int result = ConsoleTarget.Check(device, console, mods, compiler);
            if (result != 0)
                return result;
        }

        if (skipped.Count != 0)
            Console.WriteLine("Not checked for " + string.Join(" or ", skipped.ConvertAll(device => device.Name)) +
                              ". " + SetGame(skipped) + " to check it.");
        return 0;
    }

    private static void ReportCalls(string mod, List<ConsoleDevice> consoles)
    {
        var diagnostics = new LaunchDiagnostics();
        foreach (ModEntry entry in Discovery.ReadMods(new DiskFiles(), new List<string> { mod }, new List<string>()))
        {
            if (entry.Assembly == null)
                continue;
            FileWrites.Report(entry, diagnostics);
            if (consoles.Count != 0)
                TestedCalls.Report(entry, string.Join(" and ", consoles.ConvertAll(device => device.Name)),
                    diagnostics);
        }
    }

    private static string SetGame(List<ConsoleDevice> devices)
    {
        return "Set " + string.Join(" or ", devices.ConvertAll(device => device.Property + "Game"));
    }

    public static int RunServer(string game, List<string> mods, string api)
    {
        Manifest primary = ReadManifest(mods[0]);
        if (primary == null)
            return 3;
        if (!primary.RunsIn(true) || !primary.SupportsPlatform("pc"))
            return 0;
        Console.WriteLine("Checking " + primary.Id + " for dedicated servers");
        return CheckDesktop(game, mods, api, true);
    }

    private static Manifest ReadManifest(string mod)
    {
        string path = Path.Combine(mod, Discovery.ManifestName);
        try
        {
            return Manifest.Parse(File.ReadAllText(path), path);
        }
        catch (Exception error) when (error is LoadException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ArcLoader : error ARC011: " + error.Message);
            return null;
        }
    }

    private static int CheckDesktop(string game, List<string> mods, string api, bool server)
    {
        var inputs = new List<string>(mods);
        if (api != null)
            inputs.Add(api);
        var diagnostics = new LaunchDiagnostics();
        var launch = new DesktopLaunch
        {
            GameDir = game,
            Mods = inputs,
            Server = server,
            Check = true,
            GameArgs = new List<string>()
        };
        return diagnostics.Finish(launch.Run(diagnostics), server);
    }
}
