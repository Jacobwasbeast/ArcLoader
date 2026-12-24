using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Arc.Loader;

namespace Arc.Host;

internal static class ModPackage
{
    private static readonly DateTimeOffset s_time = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static int Run(string folder, string output)
    {
        try
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            var errors = new List<string>();
            List<ModEntry> mods = Discovery.ReadMods(new DiskFiles(), new List<string> { root }, errors);
            if (errors.Count != 0)
                return Error(string.Join(Environment.NewLine, errors));

            Manifest manifest = mods[0].Manifest;
            Directory.CreateDirectory(output);
            string path = Path.GetFullPath(Path.Combine(output, manifest.Id + "-" + manifest.Version + ".zip"));
            if (path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                return Error("Write the package outside " + root);
            int count = Write(root, manifest.Id, path);
            Console.WriteLine(path + ", " + count + " files");
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return Error(error.Message);
        }
    }

    private static int Write(string root, string id, string path)
    {
        var names = new List<string>();
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            names.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
        names.Sort(StringComparer.Ordinal);
        using FileStream stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (string name in names)
        {
            ZipArchiveEntry entry = archive.CreateEntry(id + "/" + name, CompressionLevel.Optimal);
            entry.LastWriteTime = s_time;
            entry.ExternalAttributes = 0;
            using Stream target = entry.Open();
            using FileStream source = File.OpenRead(Path.Combine(root, name));
            source.CopyTo(target);
        }

        return names.Count;
    }

    private static int Error(string message)
    {
        Console.Error.WriteLine("ArcLoader : error ARC025: " + message);
        return 2;
    }
}
