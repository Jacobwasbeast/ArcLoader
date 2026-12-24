using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Arc.Loader;
using Arc.Mixin;

namespace Arc.Host;

internal static class WiiUTarget
{
    public static int Check(string target, List<string> mods, string compiler, string report = null)
    {
        var diagnostics = new LaunchDiagnostics(report);
        int result;
        try
        {
            result = Compile(target, mods, compiler, diagnostics);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or LoadException
                                       or BadImageFormatException or System.ComponentModel.Win32Exception)
        {
            diagnostics.Error("ARC003", ex.Message, "Check the staged target and C1 host.", "Wii U");
            result = 2;
        }

        return diagnostics.Finish(result, "wiiu");
    }

    private static int Compile(string target, List<string> mods, string compiler, LaunchDiagnostics diagnostics)
    {
        target = Path.GetFullPath(target);
        compiler ??= Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "c1host.exe" : "c1host");
        if (mods.Count == 0)
        {
            diagnostics.Error("ARC003", "Supply at least one --mod folder.", "Select the built mod folder.", "Wii U");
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
            diagnostics.Error("ARC003", "Cannot check mods. Missing " + path, "Check the staged target and C1 host.", "Wii U");
            return 2;
        }

        string bundled = Path.Combine(target, "bundled");
        if (!Directory.Exists(bundled))
        {
            diagnostics.Error("ARC003", "Cannot check mods. Missing " + bundled, "Restore the bundled mod directory.", "Wii U");
            return 2;
        }

        DirectoryInfo work = Directory.CreateTempSubdirectory("arc-check-");
        try
        {
            string image = Path.Combine(work.FullName, "woven.dll");
            int result = Weave(Path.Combine(target, "T4WiiU.dll"), bundled, null, image, mods, diagnostics);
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
        var reported = new HashSet<string>();
        foreach (Injection hook in woven.Injections)
        {
            (string feature, string version) = RequirementOf(hook);
            if (feature == null || VersionRange.Satisfies(loaderVersion, ">=" + version))
                continue;
            string message = hook.Where + ": " + feature + " requires ArcLoader " + version +
                             " or newer. This Wii U target includes " + loaderVersion + ".";
            if (reported.Add(message))
                woven.Errors.Add(message);
        }
    }

    private static (string Feature, string Version) RequirementOf(Injection hook)
    {
        if (hook.LocalCount != 0)
            return ("a [Local] parameter", "0.14.0");
        if (hook.From != null || hook.To != null)
            return ("From and To", "0.14.0");
        if (hook.IsFieldWrite)
            return ("a hook on a field write", "0.14.0");
        if (hook.IsConditional)
            return ("WhenLoaded", "0.14.0");
        if (hook.Kind > InjectionKind.Overwrite)
            return (hook.Kind.ToString(), "0.10.0");
        if (hook.ExtendedArguments)
            return ("a handler with extra or ref method arguments", "0.10.0");
        if (hook.GroupName != null)
            return ("injection group " + hook.GroupName, "0.9.0");
        if (hook.At == At.Return && hook.Ordinal >= 0)
            return ("a return ordinal", "0.8.1");
        return (null, null);
    }

    public static int Weave(string gamePath, string bundledDir, string modsDir, string dump,
        List<string> explicitMods = null, LaunchDiagnostics diagnostics = null)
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
        string modsFolder = Path.GetFullPath(modsDir ?? "mods").Replace('\\', '/');
        List<ModEntry> found = explicitMods == null
            ? Discovery.Scan(files, modsFolder, scanErrors)
            : Discovery.ReadMods(files, explicitMods, scanErrors);
        LoadPlan plan = Planner.Plan(builtIn, found, "wiiu", scanErrors, gameBuild: build.GameId,
            disabled: explicitMods == null ? Discovery.ReadDisabled(files, modsFolder) : null);
        diagnostics ??= new LaunchDiagnostics();
        diagnostics.ReportPlan(plan, found, build.GameId, build.LoaderVersion);
        if (!plan.Ok)
            return 3;
        if (explicitMods != null && !plan.Mods.Contains(found[0]))
        {
            diagnostics.Error("ARC003", found[0].Manifest.Id + " is excluded from this target",
                "Check the mod platform declaration.", found[0].Manifest.Id);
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
            diagnostics.Error("ARC017", error.Message, "Verify the staged game and mod assemblies.", "Wii U");
            return 3;
        }

        if (diagnostics.HasReport)
            diagnostics.RecordHooks(new Arc.Metadata.Module(Arc.Metadata.Image.Read(gamePath, game)), woven);
        if (woven.Ok)
            CheckHookSupport(woven, build.LoaderVersion);

        for (int i = 0; i < woven.Errors.Count; ++i)
            diagnostics.Error("ARC014", woven.Errors[i], "Check the target method and supported game build.");
        if (!woven.Ok)
            return 4;
        if (explicitMods != null)
        {
            diagnostics.ReportMatches(woven.Injections);
            var names = new Arc.Metadata.Module(Arc.Metadata.Image.Read(gamePath, game));
            foreach (ModEntry mod in wovenMods)
                new EnumNames(mod, names, diagnostics).Report();
        }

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
