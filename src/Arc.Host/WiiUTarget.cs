using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Arc.Loader;
using Arc.Mixin;

namespace Arc.Host;

internal static class WiiUTarget
{
    private static readonly string[] s_bundledAliases =
    {
        "ConsolesForever.Common", "ConsolesForever.Server", "ConsolesForever", "ConsolesForever.Platform.WiiU",
        "Arc.Runtime", "Arc.Game"
    };

    private static string LoaderVersion(byte[] game)
    {
        using MemoryStream stream = new MemoryStream(game, false);
        using PEReader image = new PEReader(stream);
        MetadataReader reader = image.GetMetadataReader();
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            if (!reader.StringComparer.Equals(type.Name, nameof(ArcVersion)) ||
                !reader.StringComparer.Equals(type.Namespace, typeof(ArcVersion).Namespace))
                continue;

            foreach (FieldDefinitionHandle fieldHandle in type.GetFields())
            {
                FieldDefinition field = reader.GetFieldDefinition(fieldHandle);
                if (!reader.StringComparer.Equals(field.Name, nameof(ArcVersion.Value)) ||
                    field.GetDefaultValue().IsNil)
                    continue;
                Constant value = reader.GetConstant(field.GetDefaultValue());
                if (value.TypeCode == ConstantTypeCode.String)
                {
                    BlobReader bytes = reader.GetBlobReader(value.Value);
                    string version = bytes.ReadUTF16(bytes.Length);
                    if (SemVer.TryParse(version, out _))
                        return version;
                }
            }
        }

        throw new LoadException("The Wii U assembly has no readable ArcLoader version");
    }

    public static int Check(string target, List<string> mods, string compiler)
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

    public static int Weave(string gamePath, string bundledDir, string modsDir, string dump,
        List<string> explicitMods = null)
    {
        byte[] game = File.ReadAllBytes(gamePath);
        List<string> scanErrors = new List<string>();
        List<ModEntry> builtIn = new List<ModEntry>
        {
            new ModEntry
            {
                Manifest = Program.LoaderManifest(null, LoaderVersion(game)), Folder = "builtin", BuiltIn = true
            }
        };
        List<string> aliases = new List<string>(s_bundledAliases);
        if (bundledDir != null)
        {
            List<ModEntry> bundled = Discovery.ScanBundled(new DiskFiles(),
                Path.GetFullPath(bundledDir).Replace('\\', '/'), scanErrors);
            for (int i = 0; i < bundled.Count; ++i)
            {
                builtIn.Add(bundled[i]);
                if (bundled[i].Manifest.Assembly != null)
                    aliases.Add(Path.GetFileNameWithoutExtension(bundled[i].Manifest.Assembly));
            }
        }

        DiskFiles files = new DiskFiles();
        List<ModEntry> found = explicitMods == null
            ? Discovery.Scan(files, Path.GetFullPath(modsDir ?? "mods").Replace('\\', '/'), scanErrors)
            : Discovery.ReadMods(files, explicitMods, scanErrors);
        LoadPlan plan = Planner.Plan(builtIn, found, "wiiu", scanErrors);
        Program.ReportPlan(plan);
        if (!plan.Ok)
            return 3;
        if (explicitMods != null && !plan.Mods.Contains(found[0]))
        {
            Console.Error.WriteLine("Wii U : error ARC003: " + found[0].Manifest.Id + " is excluded from this target");
            return 3;
        }

        List<ModEntry> wovenMods = new List<ModEntry>();
        WeaveResult woven = Pipeline.WeaveBundled(Path.GetFileNameWithoutExtension(gamePath), game, aliases.ToArray(),
            plan, wovenMods,
            "/vol/external01/wiiu/ConsolesForever", "/vol/external01/wiiu/ConsolesForever/config");
        for (int i = 0; i < woven.Errors.Count; ++i)
            Console.Error.WriteLine("ArcLoader : error ARC014: " + woven.Errors[i]);
        if (!woven.Ok)
            return 4;
        if (explicitMods != null)
            Program.ReportMatches(woven.Injections);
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
