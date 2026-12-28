using System.Collections.Generic;
using System.Text;

namespace Arc.Loader;

public static class Discovery
{
    public const string ManifestName = "arc.mod.json";
    public const string NestedFolder = "mods";
    public const string DisabledName = "disabled.txt";

    public static List<ModEntry> Scan(IModFiles files, string modsDir, List<string> errors)
    {
        return Scan(files, modsDir, errors, false);
    }

    public static List<ModEntry> ScanBundled(IModFiles files, string bundledDir, List<string> errors)
    {
        return Scan(files, bundledDir, errors, true);
    }

    public static List<string> ReadDisabled(IModFiles files, string modsDir)
    {
        List<string> ids = new List<string>();
        string path = modsDir + "/" + DisabledName;
        if (!files.Exists(path))
            return ids;
        string[] lines = Encoding.UTF8.GetString(files.Read(path)).Split('\n');
        for (int i = 0; i < lines.Length; ++i)
        {
            string id = lines[i].Trim();
            if (id.Length != 0 && !ids.Contains(id))
                ids.Add(id);
        }

        return ids;
    }

    private static List<ModEntry> Scan(IModFiles files, string modsDir, List<string> errors, bool bundled)
    {
        List<ModEntry> found = new List<ModEntry>();
        ReadFolder(files, modsDir, null, bundled, found, errors);
        return found;
    }

    private static void ReadFolder(IModFiles files, string modsDir, ModEntry parent, bool bundled,
        List<ModEntry> found, List<string> errors)
    {
        if (!files.Exists(modsDir))
            return;
        List<string> dirs = files.Directories(modsDir);
        dirs.Sort(string.CompareOrdinal);
        for (int i = 0; i < dirs.Count; ++i)
            if (files.Exists(dirs[i] + "/" + ManifestName))
                ReadMod(files, dirs[i], parent, bundled, found, errors);
    }

    public static List<ModEntry> ReadMods(IModFiles files, List<string> directories, List<string> errors)
    {
        List<ModEntry> found = new List<ModEntry>();
        for (int i = 0; i < directories.Count; ++i)
        {
            string folder = directories[i].Replace('\\', '/').TrimEnd('/');
            if (!files.Exists(folder + "/" + ManifestName))
                errors.Add("Missing manifest " + folder + "/" + ManifestName);
            else
                ReadMod(files, folder, null, false, found, errors);
        }

        return found;
    }

    private static void ReadMod(IModFiles files, string dir, ModEntry parent, bool bundled, List<ModEntry> found,
        List<string> errors)
    {
        string manifestPath = dir + "/" + ManifestName;
        try
        {
            Manifest m = Manifest.Parse(Encoding.UTF8.GetString(files.Read(manifestPath)), manifestPath);
            byte[] image = null;
            if (m.Assembly != null && !bundled)
            {
                string asm = dir + "/" + m.Assembly;
                if (!files.Exists(asm))
                    throw new LoadException(manifestPath + ": assembly " + m.Assembly + " is missing");
                image = files.Read(asm);
            }

            ModEntry mod = new ModEntry
            {
                Manifest = m,
                Folder = dir,
                BuiltIn = bundled,
                Assembly = image,
                Parent = parent
            };
            found.Add(mod);
            if (!bundled)
                ReadFolder(files, dir + "/" + NestedFolder, mod, false, found, errors);
        }
        catch (LoadException ex)
        {
            errors.Add(ex.Message);
        }
    }
}
