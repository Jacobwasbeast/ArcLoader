using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Arc.Loader;
using Arc.Mixin;

namespace Arc.Host;

internal static class ConsoleTarget
{
    public static int Check(ConsoleDevice device, string path, List<string> mods, string compiler,
        string report = null)
    {
        var diagnostics = new LaunchDiagnostics(report);
        int result;
        try
        {
            result = Compile(ConsoleGame.Open(device, path), mods, compiler, diagnostics);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or LoadException
                                       or BadImageFormatException or System.ComponentModel.Win32Exception)
        {
            diagnostics.Error("ARC003", ex.Message, "Check " + device.Property + "Game and the mod compiler.",
                device.Name);
            result = 2;
        }

        return diagnostics.Finish(result, device.Id);
    }

    public static int Export(ConsoleDevice device, string path, string destination)
    {
        try
        {
            ConsoleGame.Open(device, path).Export(destination);
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or LoadException)
        {
            Console.Error.WriteLine("ArcLoader : error ARC003: " + error.Message);
            return 2;
        }
    }

    private static int Compile(ConsoleGame game, List<string> mods, string compiler, LaunchDiagnostics diagnostics)
    {
        compiler ??= Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "c1host.exe" : "c1host");
        if (mods.Count == 0)
        {
            diagnostics.Error("ARC003", "Supply at least one --mod folder.", "Select the built mod folder.",
                game.Device.Name);
            return 2;
        }

        foreach (string path in new[]
                 {
                     compiler, game.Assembly, game.Program, Path.Combine(game.Folder, "game.arcmap"),
                     Path.Combine(game.Folder, "System.Private.CoreLib.dll")
                 })
        {
            if (File.Exists(path))
                continue;
            diagnostics.Error("ARC003", "Cannot check mods. Missing " + path,
                "Check " + game.Device.Property + "Game and the mod compiler.", game.Device.Name);
            return 2;
        }

        if (!Directory.Exists(game.Bundled))
        {
            diagnostics.Error("ARC003", "Cannot check mods. Missing " + game.Bundled,
                "Restore the bundled mod directory.", game.Device.Name);
            return 2;
        }

        DirectoryInfo work = Directory.CreateTempSubdirectory("arc-check-");
        try
        {
            string image = Path.Combine(work.FullName, "woven.dll");
            int result = Weave(game.Device, game.Assembly, game.Bundled, null, image, mods, diagnostics);
            if (result != 0)
                return result;
            ProcessStartInfo start = new ProcessStartInfo(Runnable(compiler, work)) { UseShellExecute = false };
            start.ArgumentList.Add("--check");
            start.ArgumentList.Add(game.Folder);
            start.ArgumentList.Add(game.Program);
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

    private static string Runnable(string compiler, DirectoryInfo work)
    {
        if (OperatingSystem.IsWindows() || File.GetUnixFileMode(compiler).HasFlag(UnixFileMode.UserExecute))
            return Path.GetFullPath(compiler);
        string copy = Path.Combine(work.FullName, Path.GetFileName(compiler));
        File.Copy(compiler, copy);
        File.SetUnixFileMode(copy, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return copy;
    }

    private static void CheckHookSupport(ConsoleDevice device, WeaveResult woven, string loaderVersion)
    {
        var reported = new HashSet<string>();
        foreach (Injection hook in woven.Injections)
        {
            (string feature, string version) = RequirementOf(hook);
            if (feature == null || VersionRange.Satisfies(loaderVersion, ">=" + version))
                continue;
            string message = hook.Where + ": " + feature + " requires ArcLoader " + version +
                             " or newer. This " + device.Name + " game includes " + loaderVersion + ".";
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

    public static int Weave(ConsoleDevice device, string gamePath, string bundledDir, string modsDir, string dump,
        List<string> explicitMods = null, LaunchDiagnostics diagnostics = null)
    {
        byte[] game = File.ReadAllBytes(gamePath);
        TargetBuild build = TargetBuild.Read(game);
        if (!SemVer.TryParse(build.LoaderVersion, out _))
            throw new LoadException("The " + device.Name + " assembly has no readable ArcLoader version");
        List<string> scanErrors = new List<string>();
        List<ModEntry> builtIn = BuiltInMods.Create(build.LoaderVersion, build.GameVersion);
        if (bundledDir != null)
        {
            List<ModEntry> bundled = Discovery.ScanBundled(new DiskFiles(),
                Path.GetFullPath(bundledDir).Replace('\\', '/'), scanErrors, false);
            builtIn.AddRange(bundled);
        }

        DiskFiles files = new DiskFiles();
        string modsFolder = Path.GetFullPath(modsDir ?? "mods").Replace('\\', '/');
        List<ModEntry> found = explicitMods == null
            ? Discovery.Scan(files, modsFolder, scanErrors)
            : Discovery.ReadMods(files, explicitMods, scanErrors);
        LoadPlan plan = Planner.Plan(builtIn, found, device.Id, scanErrors, gameBuild: build.GameId,
            disabled: explicitMods == null ? Discovery.ReadDisabled(files, modsFolder) : null);
        diagnostics ??= new LaunchDiagnostics();
        diagnostics.ReportPlan(plan, found, build.GameId, build.LoaderVersion, device.Name);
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
            woven = Pipeline.WeaveBundled(Path.GetFileNameWithoutExtension(gamePath), game,
                ConsoleAssemblies.Aliases(builtIn),
                plan, wovenMods, device.GameRoot, device.GameRoot + "/config");
        }
        catch (Arc.Metadata.MetadataException error)
        {
            diagnostics.Error("ARC017", error.Message, "Verify the staged game and mod assemblies.", device.Name);
            return 3;
        }

        if (diagnostics.HasReport)
            diagnostics.RecordHooks(new Arc.Metadata.Module(Arc.Metadata.Image.Read(gamePath, game)), woven);
        if (woven.Ok)
            CheckHookSupport(device, woven, build.LoaderVersion);

        for (int i = 0; i < woven.Errors.Count; ++i)
            diagnostics.Error("ARC014", woven.Errors[i], "Check the target method and supported game build.");
        if (!woven.Ok)
            return 4;
        if (explicitMods != null)
        {
            diagnostics.ReportMatches(woven.Injections);
            var names = new Arc.Metadata.Module(Arc.Metadata.Image.Read(gamePath, game));
            foreach (ModEntry mod in wovenMods)
                new ConsoleCalls(mod, names, device, diagnostics).Report();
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
