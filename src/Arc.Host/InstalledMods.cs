using System;
using System.Collections.Generic;
using System.IO;
using Arc.Loader;

namespace Arc.Host;

internal static class InstalledMods
{
    public static int List(string modsDir, string gameDir, bool server)
    {
        try
        {
            string root = Root(modsDir);
            LoadPlan plan = Plan(root, gameDir, server);
            foreach (ModEntry mod in plan.Mods)
                Console.WriteLine(mod.Manifest.Id + " " + mod.Manifest.Version + "  " + Origin(root, mod));
            foreach (string id in Discovery.ReadDisabled(new DiskFiles(), root))
                Console.WriteLine(id + "  turned off");
            foreach (string warning in plan.Warnings)
                Console.Error.WriteLine("ArcLoader : warning ARC010: " + warning);
            foreach (string error in plan.Errors)
                Console.Error.WriteLine("ArcLoader : error ARC011: " + error);
            return plan.Ok ? 0 : 3;
        }
        catch (Exception error) when (IsInputError(error))
        {
            return Failed(error.Message);
        }
    }

    public static int SetEnabled(string modsDir, string id, bool enabled)
    {
        try
        {
            string root = Root(modsDir);
            List<string> disabled = Discovery.ReadDisabled(new DiskFiles(), root);
            if (enabled)
            {
                if (!disabled.Contains(id))
                    return Failed(id + " is not turned off");
            }
            else
            {
                List<ModEntry> installed = Scan(root);
                if (!installed.Exists(mod => mod.Manifest.Id == id))
                    return Failed(id + " is not in " + root);
                foreach (ModEntry mod in installed)
                foreach (ModDependency need in mod.Manifest.Depends)
                    if (need.Kind == DependencyKind.Required && need.ModId == id &&
                        !disabled.Contains(mod.Manifest.Id))
                        Console.WriteLine(mod.Manifest.Id + " needs " + id + ". Turn it off too.");
            }

            new ModsFolder(root).SetEnabled(id, enabled);
            Console.WriteLine(id + (enabled ? " is on" : " is off"));
            return 0;
        }
        catch (Exception error) when (IsInputError(error))
        {
            return Failed(error.Message);
        }
    }

    internal static string Root(string modsDir)
    {
        string root = Path.GetFullPath(modsDir).Replace('\\', '/').TrimEnd('/');
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException("Mods folder not found: " + root);
        return root;
    }

    internal static List<ModEntry> Scan(string root)
    {
        List<string> errors = new List<string>();
        List<ModEntry> mods = Discovery.Scan(new DiskFiles(), root, errors);
        if (errors.Count != 0)
            throw new LoadException(string.Join(Environment.NewLine, errors));
        return mods;
    }

    internal static bool IsInputError(Exception error)
    {
        return error is IOException or UnauthorizedAccessException or ArgumentException or LoadException
            or BadImageFormatException;
    }

    internal static int Failed(string message)
    {
        Console.Error.WriteLine("ArcLoader : error ARC029: " + message);
        return 2;
    }

    private static LoadPlan Plan(string root, string gameDir, bool server)
    {
        List<string> errors = new List<string>();
        List<ModEntry> found = Discovery.Scan(new DiskFiles(), root, errors);
        TargetBuild build = TargetBuild.Read(File.ReadAllBytes(Path.Combine(gameDir, "ConsolesForever.Common.dll")));
        List<ModEntry> builtIn = BuiltInMods.Create(ArcVersion.Value, build.GameVersion);
        return Planner.Plan(builtIn, found, "pc", errors, server, build.GameId,
            Discovery.ReadDisabled(new DiskFiles(), root));
    }

    private static string Origin(string root, ModEntry mod)
    {
        if (mod.BuiltIn)
            return "built in";
        string folder = Path.GetRelativePath(root, mod.Folder).Replace('\\', '/');
        return mod.Parent == null ? folder : folder + " (included in " + mod.Parent.Manifest.Id + ")";
    }
}
