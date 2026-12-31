using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Arc.Loader;

namespace Arc.Host;

public sealed class AppLaunch
{
    private readonly GameContext _context;

    private AppLaunch(GameContext context)
    {
        _context = context;
    }

    public static bool HasMods(string modsDir)
    {
        if (!Directory.Exists(modsDir))
            return false;
        foreach (string folder in Directory.EnumerateDirectories(modsDir))
            if (File.Exists(Path.Combine(folder, Discovery.ManifestName)))
                return true;
        return false;
    }

    public static AppLaunch Prepare(string platform, string filesDir, string modsDir,
        out IReadOnlyList<string> problems, Action<string, int, int> progress = null)
    {
        ModLoader.SetLog(new ConsoleSink());
        var diagnostics = new LaunchDiagnostics();
        var launch = new GameLaunch
        {
            GameDir = Path.Combine(filesDir, "game"),
            LoaderDir = filesDir,
            BundledDir = Path.Combine(filesDir, "bundled"),
            ModsDir = modsDir,
            Platform = platform,
            Progress = progress
        };
        int code = launch.TryPrepare(diagnostics, out GameContext context);
        problems = diagnostics.Problems;
        if (code == 0)
            return new AppLaunch(context);
        diagnostics.SaveLog(Path.GetFullPath(GameLaunch.StartupLog));
        return null;
    }

    public Type Loaded(Type type)
    {
        return _context.LoadFromAssemblyName(new AssemblyName(type.Assembly.GetName().Name))
            .GetType(type.FullName, true);
    }

    public string Run(Action start)
    {
        try
        {
            start();
            return null;
        }
        catch (ModInitializationException failure)
        {
            CrashSection.Write(failure);
            return failure.Message;
        }
    }
}
