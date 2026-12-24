using System;
using System.Collections.Generic;
using System.IO;
using Arc.Loader;

namespace Arc.Host;

internal static class ProjectCheck
{
    public static int Run(string game, List<string> mods, string api, bool server, string target, string compiler)
    {
        Manifest primary;
        string path = Path.Combine(mods[0], Discovery.ManifestName);
        try
        {
            primary = Manifest.Parse(File.ReadAllText(path), path);
        }
        catch (Exception error) when (error is LoadException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ArcLoader : error ARC011: " + error.Message);
            return 3;
        }

        if (!primary.RunsIn(server))
        {
            Console.Error.WriteLine("ArcLoader : error ARC019: Set ArcSide to " + primary.Environment +
                                    " to check " + primary.Id + ".");
            return 3;
        }

        bool desktop = primary.SupportsPlatform("pc");
        bool console = !server && primary.SupportsPlatform("wiiu");
        if (!desktop && !console)
        {
            Console.Error.WriteLine("ArcLoader : error ARC011: No supported build target for " + primary.Id +
                                    ". Check platforms and ArcSide.");
            return 3;
        }

        if (console && target == null && !desktop)
        {
            Console.Error.WriteLine("Wii U : error ARC003: Set ArcWiiUTarget to the staged arc folder for " +
                                    primary.Id + ".");
            return 2;
        }

        if (!ContentCheck.Run(mods[0]))
            return 3;

        if (desktop)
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
            int result = diagnostics.Finish(launch.Run(diagnostics), server);
            if (result != 0)
                return result;
        }

        if (console && target != null)
            return WiiUTarget.Check(target, mods, compiler);
        if (console)
            Console.WriteLine("Arc SDK checked desktop only. Set ArcWiiUTarget to check Wii U.");
        return 0;
    }
}
