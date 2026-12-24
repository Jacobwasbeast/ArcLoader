using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Arc.Loader;

namespace Arc.Host;

internal sealed class ModSet
{
    private static readonly JsonSerializerOptions s_format = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public int SchemaVersion { get; init; } = 1;
    public List<ModSetEntry> Mods { get; init; } = new List<ModSetEntry>();
    public List<string> Disabled { get; init; } = new List<string>();
    public SortedDictionary<string, string> Config { get; init; } = new SortedDictionary<string, string>(StringComparer.Ordinal);

    public static int Export(string modsDir, string path, string configDir)
    {
        try
        {
            ModSet set = Read(InstalledMods.Root(modsDir), configDir);
            File.WriteAllText(path, JsonSerializer.Serialize(set, s_format) + "\n");
            Console.WriteLine(Path.GetFullPath(path) + ", " + set.Mods.Count + " mods");
            return 0;
        }
        catch (Exception error) when (InstalledMods.IsInputError(error))
        {
            return InstalledMods.Failed(error.Message);
        }
    }

    public static int Check(string modsDir, string path, string configDir)
    {
        try
        {
            ModSet wanted = JsonSerializer.Deserialize<ModSet>(File.ReadAllText(path), s_format);
            if (wanted is not { SchemaVersion: 1 })
                return InstalledMods.Failed(path + " was made by a newer ArcLoader");
            List<string> differences = wanted.Compare(Read(InstalledMods.Root(modsDir), configDir), configDir != null);
            foreach (string difference in differences)
                Console.Error.WriteLine("ArcLoader : error ARC030: " + difference);
            if (differences.Count == 0)
                Console.WriteLine("The mods match " + path);
            return differences.Count == 0 ? 0 : 3;
        }
        catch (System.Text.Json.JsonException error)
        {
            return InstalledMods.Failed(path + ": " + error.Message);
        }
        catch (Exception error) when (InstalledMods.IsInputError(error))
        {
            return InstalledMods.Failed(error.Message);
        }
    }

    private static ModSet Read(string root, string configDir)
    {
        ModSet set = new ModSet { Disabled = Discovery.ReadDisabled(new DiskFiles(), root) };
        set.Disabled.Sort(StringComparer.Ordinal);
        foreach (ModEntry mod in InstalledMods.Scan(root))
        {
            if (mod.Parent != null)
                continue;
            Manifest manifest = mod.Manifest;
            set.Mods.Add(new ModSetEntry(manifest.Id, manifest.Version, HashFolder(mod.Folder),
                manifest.Contact.FirstOrDefault(link => link.Key == "homepage").Value));
        }

        set.Mods.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        if (configDir != null)
            foreach (string name in Files(configDir))
                set.Config[name] = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(configDir, name))));
        return set;
    }

    private List<string> Compare(ModSet installed, bool compareConfig)
    {
        List<string> differences = new List<string>();
        foreach (ModSetEntry mod in Mods)
        {
            ModSetEntry other = installed.Mods.Find(entry => entry.Id == mod.Id);
            string source = mod.Homepage == null ? "" : ". See " + mod.Homepage;
            if (other == null)
                differences.Add(mod.Id + " " + mod.Version + " is missing" + source);
            else if (other.Version != mod.Version)
                differences.Add(mod.Id + " must be " + mod.Version + ", but " + other.Version + " is installed" + source);
            else if (other.Sha256 != mod.Sha256)
                differences.Add(mod.Id + " " + mod.Version + " has different files" + source);
        }

        foreach (ModSetEntry mod in installed.Mods)
            if (!Mods.Exists(entry => entry.Id == mod.Id))
                differences.Add(mod.Id + " " + mod.Version + " is not part of the set");
        foreach (string id in Disabled.Except(installed.Disabled))
            differences.Add(id + " must be turned off");
        foreach (string id in installed.Disabled.Except(Disabled))
            differences.Add(id + " must be turned on");
        if (!compareConfig)
            return differences;
        foreach (KeyValuePair<string, string> file in Config)
            if (!installed.Config.TryGetValue(file.Key, out string hash))
                differences.Add("config " + file.Key + " is missing");
            else if (hash != file.Value)
                differences.Add("config " + file.Key + " is different");
        return differences;
    }

    private static string HashFolder(string folder)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string name in Files(folder))
        {
            byte[] content = File.ReadAllBytes(Path.Combine(folder, name));
            hash.AppendData(Encoding.UTF8.GetBytes(name + "\0" + content.Length + "\0"));
            hash.AppendData(content);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static List<string> Files(string folder)
    {
        List<string> names = new List<string>();
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            names.Add(Path.GetRelativePath(folder, file).Replace('\\', '/'));
        names.Sort(StringComparer.Ordinal);
        return names;
    }
}
