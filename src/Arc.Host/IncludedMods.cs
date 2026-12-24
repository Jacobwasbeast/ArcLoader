using System;
using System.IO;
using Arc.Loader;

namespace Arc.Host;

internal static class IncludedMods
{
    public static int Run(string modDir, string[] libraries)
    {
        try
        {
            string nested = Path.Combine(Path.GetFullPath(modDir), Discovery.NestedFolder);
            if (Directory.Exists(nested))
                Directory.Delete(nested, true);
            foreach (string library in libraries)
            {
                string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(library));
                string manifestPath = Path.Combine(source, Discovery.ManifestName);
                Manifest manifest = Manifest.Parse(File.ReadAllText(manifestPath), manifestPath);
                string target = Path.Combine(nested, manifest.Id);
                if (Directory.Exists(target))
                    return InstalledMods.Failed(manifest.Id + " is included twice");
                foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                {
                    string copy = Path.Combine(target, Path.GetRelativePath(source, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(copy));
                    File.Copy(file, copy);
                }

                Console.WriteLine("Included " + manifest.Id + " " + manifest.Version);
            }

            return 0;
        }
        catch (Exception error) when (InstalledMods.IsInputError(error))
        {
            return InstalledMods.Failed(error.Message);
        }
    }
}
