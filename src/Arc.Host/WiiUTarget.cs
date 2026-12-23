using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Arc.Loader;
using Arc.Mixin;

namespace Arc.Host;

internal static class WiiUTarget
{
    public static int Check(string target, List<string> mods, string compiler)
    {
        try
        {
            return Compile(target, mods, compiler);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or LoadException
                                       or BadImageFormatException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine("Wii U : error ARC003: " + ex.Message);
            return 2;
        }
    }

    private static int Compile(string target, List<string> mods, string compiler)
    {
        target = Path.GetFullPath(target);
        compiler ??= Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "c1host.exe" : "c1host");
        if (mods.Count == 0)
        {
            Console.Error.WriteLine("Wii U : error ARC003: Supply at least one --mod folder.");
            return 2;
        }

        foreach (string path in new[]
                 {
                     compiler, Path.Combine(target, "T4WiiU.dll"), Path.Combine(target, "game.arcmap"),
                     Path.Combine(target, "game.rpl"), Path.Combine(target, "System.Private.CoreLib.dll")
                 })
        {
            if (File.Exists(path))
                continue;
            Console.Error.WriteLine("Wii U : error ARC003: Cannot check mods. Missing " + path);
            return 2;
        }

        string bundled = Path.Combine(target, "bundled");
        if (!Directory.Exists(bundled))
        {
            Console.Error.WriteLine("Wii U : error ARC003: Cannot check mods. Missing " + bundled);
            return 2;
        }

        DirectoryInfo work = Directory.CreateTempSubdirectory("arc-check-");
        try
        {
            string image = Path.Combine(work.FullName, "woven.dll");
            int result = Weave(Path.Combine(target, "T4WiiU.dll"), bundled, null, image, mods);
            if (result != 0)
                return result;
            ProcessStartInfo start = new ProcessStartInfo(Path.GetFullPath(compiler)) { UseShellExecute = false };
            start.ArgumentList.Add("--check");
            start.ArgumentList.Add(target);
            start.ArgumentList.Add(image);
            using Process process = Process.Start(start);
            process.WaitForExit();
            return process.ExitCode;
        }
        finally
        {
            work.Delete(true);
        }
    }

    private static void CheckHookSupport(WeaveResult woven, string loaderVersion)
    {
        bool groups = VersionRange.Satisfies(loaderVersion, ">=0.9.0");
        bool returnOrdinals = VersionRange.Satisfies(loaderVersion, ">=0.8.1");
        if (groups && returnOrdinals)
            return;

        var reported = new HashSet<string>();
        foreach (Injection hook in woven.Injections)
        {
            string requirement;
            if (!groups && hook.GroupName != null)
                requirement = "injection group " + hook.GroupName + " requires ArcLoader 0.9.0";
            else if (!returnOrdinals && hook.At == At.Return && hook.Ordinal >= 0)
                requirement = "a return ordinal requires ArcLoader 0.8.1";
            else
                continue;
            string message = hook.Where + ": " + requirement + " or newer. This Wii U target includes " + loaderVersion + ".";
            if (reported.Add(message))
                woven.Errors.Add(message);
        }
    }

    public static int Weave(string gamePath, string bundledDir, string modsDir, string dump,
        List<string> explicitMods = null)
    {
        byte[] game = File.ReadAllBytes(gamePath);
        TargetBuild build = TargetBuild.Read(game);
        if (!SemVer.TryParse(build.LoaderVersion, out _))
            throw new LoadException("The Wii U assembly has no readable ArcLoader version");
        List<string> scanErrors = new List<string>();
        List<ModEntry> builtIn = new List<ModEntry>
        {
            new ModEntry
            {
                Manifest = Program.LoaderManifest(null, build.LoaderVersion), Folder = "builtin", BuiltIn = true
            }
        };
        if (bundledDir != null)
        {
            List<ModEntry> bundled = Discovery.ScanBundled(new DiskFiles(),
                Path.GetFullPath(bundledDir).Replace('\\', '/'), scanErrors);
            builtIn.AddRange(bundled);
        }

        DiskFiles files = new DiskFiles();
        List<ModEntry> found = explicitMods == null
            ? Discovery.Scan(files, Path.GetFullPath(modsDir ?? "mods").Replace('\\', '/'), scanErrors)
            : Discovery.ReadMods(files, explicitMods, scanErrors);
        LoadPlan plan = Planner.Plan(builtIn, found, "wiiu", scanErrors, gameBuild: build.GameId);
        var diagnostics = new LaunchDiagnostics();
        diagnostics.ReportPlan(plan, found, build.GameId);
        if (!plan.Ok)
            return 3;
        if (explicitMods != null && !plan.Mods.Contains(found[0]))
        {
            Console.Error.WriteLine("Wii U : error ARC003: " + found[0].Manifest.Id + " is excluded from this target");
            return 3;
        }

        List<ModEntry> wovenMods = new List<ModEntry>();
        WeaveResult woven;
        try
        {
            woven = Pipeline.WeaveBundled(Path.GetFileNameWithoutExtension(gamePath), game, WiiUAssemblies.Aliases(builtIn),
                plan, wovenMods, "/vol/external01/wiiu/ConsolesForever", "/vol/external01/wiiu/ConsolesForever/config");
        }
        catch (Arc.Metadata.MetadataException error)
        {
            Console.Error.WriteLine("Wii U : error ARC017: " + error.Message);
            return 3;
        }

        if (woven.Ok)
            CheckHookSupport(woven, build.LoaderVersion);

        for (int i = 0; i < woven.Errors.Count; ++i)
            Console.Error.WriteLine("ArcLoader : error ARC014: " + woven.Errors[i]);
        if (!woven.Ok)
            return 4;
        if (explicitMods != null)
            diagnostics.ReportMatches(woven.Injections);
        Console.WriteLine("wove " + woven.Injections.Count + " injections into " + woven.ChangedMethods.Count +
                          " methods for " + plan.Mods.Count + " mods, "
                          + woven.Unused.Count + " unused hooks left out");
        if (explicitMods == null)
        {
            Arc.Metadata.Module named = new Arc.Metadata.Module(Arc.Metadata.Image.Read(gamePath, game));
            for (int i = 0; i < woven.ChangedMethods.Count; ++i)
                Console.WriteLine("  changed 0x" + (0x06000000u | woven.ChangedMethods[i]).ToString("x8") + " " +
                                  named.MethodKey(woven.ChangedMethods[i]));
        }

        if (dump != null)
        {
            File.WriteAllBytes(dump, woven.Image);
            List<string> changed = new List<string>();
            for (int i = 0; i < woven.ChangedMethods.Count; ++i)
                changed.Add(woven.ChangedMethods[i].ToString());
            File.WriteAllLines(dump + ".changed", changed);
            List<string> modIds = new List<string>();
            for (int i = 0; i < wovenMods.Count; ++i)
            {
                string module = dump + ".mod" + i;
                File.WriteAllBytes(module, wovenMods[i].Assembly);
                if (explicitMods != null)
                    ModSymbols.WriteLocations(wovenMods[i], module + ".lines");
                modIds.Add(wovenMods[i].Manifest.Id);
            }

            File.WriteAllLines(dump + ".mods", modIds);
        }

        return 0;
    }
}
