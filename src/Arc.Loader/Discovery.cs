using System.Collections.Generic;
using System.Text;

namespace Arc.Loader;

public static class Discovery
{
    public const string ManifestName = "arc.mod.json";

    public static List<ModEntry> Scan(IModFiles files, string modsDir, List<string> errors)
    {
        return Scan(files, modsDir, errors, false);
    }

    public static List<ModEntry> ScanBundled(IModFiles files, string bundledDir, List<string> errors)
    {
        return Scan(files, bundledDir, errors, true);
    }

    private static List<ModEntry> Scan(IModFiles files, string modsDir, List<string> errors, bool bundled)
    {
        List<ModEntry> found = new List<ModEntry>();
        if (!files.Exists(modsDir))
            return found;
        List<string> dirs = files.Directories(modsDir);
        dirs.Sort(string.CompareOrdinal);
        for (int i = 0; i < dirs.Count; ++i)
        {
            string dir = dirs[i];
            string manifestPath = dir + "/" + ManifestName;
            if (!files.Exists(manifestPath))
                continue;
            try
            {
                Manifest m = Manifest.Parse(Encoding.UTF8.GetString(files.Read(manifestPath)), manifestPath);
                ModEntry e = new ModEntry { Manifest = m, Folder = dir, BuiltIn = bundled };
                if (m.Assembly != null && !bundled)
                {
                    string asm = dir + "/" + m.Assembly;
                    if (!files.Exists(asm))
                        throw new LoadException(manifestPath + ": " + m.Assembly + " is missing");
                    e.Assembly = files.Read(asm);
                }
                found.Add(e);
            }
            catch (LoadException ex)
            {
                errors.Add(ex.Message);
            }
        }
        return found;
    }
}
