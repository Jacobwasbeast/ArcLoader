using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arc.Loader;

namespace Arc.Host;

internal sealed class PackagedLibrary
{
    public const string Option = "--library";
    private const int VersionNumbers = 3;
    private readonly string _file;
    private readonly string _name;

    public PackagedLibrary(string file, string version)
    {
        _file = Path.GetFullPath(file);
        _name = Path.GetFileNameWithoutExtension(_file);
        Id = new string(_name.ToLowerInvariant().Select(letter => char.IsAsciiLetterOrDigit(letter) ? letter : '-')
            .ToArray());
        Version = Shortened(version);
    }

    public string Id { get; }
    public string Version { get; }

    public void Write(string folder)
    {
        Directory.CreateDirectory(folder);
        File.Copy(_file, Path.Combine(folder, Path.GetFileName(_file)));
        foreach (string license in Licenses())
            File.Copy(license, Path.Combine(folder, Path.GetFileName(license)));
        var manifest = new Dictionary<string, object>
        {
            ["schemaVersion"] = 1.0,
            ["id"] = Id,
            ["name"] = _name,
            ["version"] = Version,
            ["description"] = "A library used by other mods",
            ["assembly"] = Path.GetFileName(_file)
        };
        File.WriteAllText(Path.Combine(folder, Discovery.ManifestName), Json.Write(manifest));
    }

    private static string Shortened(string version)
    {
        string[] numbers = version.Split('.');
        return numbers.Length > VersionNumbers && numbers.All(number => number.All(char.IsAsciiDigit))
            ? string.Join('.', numbers.Take(VersionNumbers))
            : version;
    }

    private IEnumerable<string> Licenses()
    {
        DirectoryInfo folder = Directory.GetParent(_file);
        while (folder != null && folder.GetFiles("*.nuspec").Length == 0)
            folder = folder.Parent;
        return folder == null
            ? Enumerable.Empty<string>()
            : folder.GetFiles("*", SearchOption.TopDirectoryOnly).Where(IsLicense).Select(file => file.FullName);
    }

    private static bool IsLicense(FileInfo file)
    {
        return file.Name.StartsWith("license", StringComparison.OrdinalIgnoreCase) ||
               file.Name.StartsWith("notice", StringComparison.OrdinalIgnoreCase);
    }
}
