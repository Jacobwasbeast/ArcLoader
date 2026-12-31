using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Arc.Loader;

namespace Arc.Host;

public sealed class ModsFolder
{
    private const string Incoming = ".incoming";
    private const string PackagePattern = "*.zip";
    private readonly string _root;
    private readonly DiskFiles _files = new DiskFiles();

    public ModsFolder(string path)
    {
        _root = Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/');
    }

    public static bool HasMods(string path)
    {
        return Directory.Exists(path) && (Discovery.ModFolders(new DiskFiles(), path).Count != 0 ||
                                          Packages(path).Count != 0);
    }

    private static List<string> Packages(string path)
    {
        List<string> packages = new List<string>(Directory.GetFiles(path, PackagePattern,
            new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }));
        packages.RemoveAll(file => Path.GetFileName(file).StartsWith('.'));
        packages.Sort(StringComparer.Ordinal);
        return packages;
    }

    public List<ModEntry> Read(List<string> errors)
    {
        return Scan(_root, errors);
    }

    public List<string> Disabled()
    {
        return Discovery.ReadDisabled(_files, _root);
    }

    public void SetEnabled(string id, bool enabled)
    {
        List<string> disabled = Disabled();
        if (enabled ? !disabled.Remove(id) : disabled.Contains(id))
            return;
        if (!enabled)
            disabled.Add(id);
        string path = _root + "/" + Discovery.DisabledName;
        if (disabled.Count == 0)
            File.Delete(path);
        else
            File.WriteAllText(path, string.Join("\n", disabled) + "\n");
    }

    public void Remove(ModEntry mod)
    {
        Directory.Delete(mod.Folder, true);
        SetEnabled(mod.Manifest.Id, true);
    }

    public void AddPackages(List<string> errors)
    {
        if (!Directory.Exists(_root))
            return;
        foreach (string path in Packages(_root))
        {
            try
            {
                using (FileStream package = File.OpenRead(path))
                    foreach (ModEntry mod in Add(package))
                        Log.Info("arcloader", "added " + mod.Label + " from " + Path.GetFileName(path));
                File.Delete(path);
            }
            catch (Exception error) when (error is LoadException or IOException or UnauthorizedAccessException)
            {
                errors.Add("Could not add " + Path.GetFileName(path) + ". " + error.Message +
                           " Remove it from the mods folder to start the game.");
            }
        }
    }

    public List<ModEntry> Add(Stream package)
    {
        string incoming = _root + "/" + Incoming;
        if (Directory.Exists(incoming))
            Directory.Delete(incoming, true);
        try
        {
            using (var archive = new ZipArchive(package))
                archive.ExtractToDirectory(incoming + "/package");
            List<ModEntry> added = ReadPackage(incoming);
            foreach (ModEntry mod in added)
                Install(mod, incoming + "/replaced");
            return added;
        }
        catch (InvalidDataException)
        {
            throw new LoadException("This .zip file is damaged or is not a mod.");
        }
        finally
        {
            if (Directory.Exists(incoming))
                Directory.Delete(incoming, true);
        }
    }

    private List<ModEntry> ReadPackage(string incoming)
    {
        List<string> errors = new List<string>();
        string package = incoming + "/package";
        List<ModEntry> found = Scan(_files.Exists(package + "/" + Discovery.ManifestName) ? incoming : package, errors);
        if (errors.Count != 0)
            throw new LoadException(string.Join("\n", errors));
        if (found.Count == 0)
            throw new LoadException("There is no mod in this file.");
        return found.FindAll(mod => mod.Parent == null);
    }

    private List<ModEntry> Scan(string folder, List<string> errors)
    {
        List<string> problems = new List<string>();
        List<ModEntry> found = Discovery.Scan(_files, folder, problems);
        foreach (string problem in problems)
            errors.Add(problem.Replace(folder + "/", "", StringComparison.Ordinal));
        return found;
    }

    private void Install(ModEntry mod, string aside)
    {
        string folder = _root + "/" + mod.Manifest.Id;
        List<string> replaced = new List<string>();
        foreach (ModEntry existing in Read(new List<string>()))
        {
            if (existing.Parent != null)
                continue;
            if (existing.Manifest.Id == mod.Manifest.Id)
                replaced.Add(existing.Folder);
            else if (existing.Folder == folder)
                throw new LoadException("The folder for " + mod.Manifest.Name + " is used by " +
                                        existing.Manifest.Name + ".");
        }

        if (Directory.Exists(folder) && !replaced.Contains(folder))
            replaced.Add(folder);
        Directory.CreateDirectory(aside);
        int moved = 0;
        try
        {
            for (; moved < replaced.Count; ++moved)
                Directory.Move(replaced[moved], aside + "/" + mod.Manifest.Id + moved);
            Directory.Move(mod.Folder, folder);
        }
        catch
        {
            while (moved-- > 0)
                Directory.Move(aside + "/" + mod.Manifest.Id + moved, replaced[moved]);
            throw;
        }
    }
}
