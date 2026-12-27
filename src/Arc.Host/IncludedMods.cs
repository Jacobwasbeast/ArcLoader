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
            for (int index = 0; index < libraries.Length; ++index)
            {
                string library = libraries[index];
                if (library == PackagedLibrary.Option && index + 2 < libraries.Length)
                {
                    var package = new PackagedLibrary(libraries[index + 1], libraries[index + 2]);
                    package.Write(Path.Combine(nested, package.Id));
                    Console.WriteLine("Included " + package.Id + " " + package.Version);
                    index += 2;
                    continue;
                }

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
