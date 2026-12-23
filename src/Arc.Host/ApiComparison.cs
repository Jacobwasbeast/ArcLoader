using System;
using System.Collections.Generic;
using System.IO;
using Arc.Loader;
using Arc.Metadata;

namespace Arc.Host;

internal static class ApiComparison
{
    public static int Run(string previous, string current)
    {
        try
        {
            List<string> errors = new();
            List<ModEntry> mods = Discovery.ReadMods(new DiskFiles(), new List<string>
            {
                Path.GetFullPath(previous), Path.GetFullPath(current)
            }, errors);
            if (errors.Count != 0)
                return Error(string.Join(Environment.NewLine, errors));

            ModEntry oldMod = mods[0];
            ModEntry newMod = mods[1];
            if (oldMod.Manifest.Id != newMod.Manifest.Id)
                return Error("Cannot compare different mods " + oldMod.Manifest.Id + " and " + newMod.Manifest.Id);
            if (oldMod.Assembly == null || newMod.Assembly == null)
                return Error("Supply two built folders containing a managed mod.");

            string id = newMod.Manifest.Id;
            SortedSet<string> before = ApiSurface.Read(id, oldMod.Assembly);
            SortedSet<string> after = ApiSurface.Read(id, newMod.Assembly);
            int removed = WriteChanges("-", before, after);
            int added = WriteChanges("+", after, before);
            Console.WriteLine(id + " " + oldMod.Manifest.Version + " -> " + newMod.Manifest.Version +
                              ", " + removed + " removed, " + added + " added.");

            if (!SemVer.TryParse(oldMod.Manifest.Version, out SemVer oldVersion) ||
                !SemVer.TryParse(newMod.Manifest.Version, out SemVer newVersion))
                return Error("Invalid version for " + id);
            int order = SemVer.Compare(newVersion, oldVersion);
            if (order < 0)
                return Error(id + " is older than the reference version " + oldMod.Manifest.Version);
            if (order == 0 && (removed != 0 || added != 0))
                return Error("Public signatures changed in " + id + ". Raise the version in arc.mod.json above " +
                             oldMod.Manifest.Version + ".");
            if (removed != 0)
                Console.Error.WriteLine(id + " : warning ARC016: Review removed signatures before releasing.");
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or MetadataException
                                      or LoadException or ArgumentException)
        {
            return Error(error.Message);
        }
    }

    private static int WriteChanges(string marker, SortedSet<string> source, SortedSet<string> other)
    {
        int count = 0;
        foreach (string signature in source)
        {
            if (other.Contains(signature))
                continue;
            Console.WriteLine(marker + " " + signature);
            ++count;
        }

        return count;
    }

    private static int Error(string message)
    {
        Console.Error.WriteLine("ArcLoader : error ARC015: " + message);
        return 2;
    }
}
