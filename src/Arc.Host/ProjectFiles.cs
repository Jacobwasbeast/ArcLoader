using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Arc.Host;

internal sealed class ProjectFiles
{
    private const int PollMilliseconds = 400;
    private const string ManifestName = "arc.mod.json";

    private static readonly string[] s_roots = { "generated", "" };
    private static readonly string[] s_folders = { "assets", "data", "resourcepacks" };

    private readonly string _project;
    private readonly ModContainer _mod;
    private Dictionary<string, FileInfo> _applied;
    private Dictionary<string, FileInfo> _seen;
    private string _manifest;

    private ProjectFiles(string project, ModContainer mod)
    {
        _project = project;
        _mod = mod;
        _applied = Scan();
        _seen = _applied;
        _manifest = File.ReadAllText(Path.Combine(project, ManifestName));
    }

    public static void Watch(string project, ModContainer mod)
    {
        var files = new ProjectFiles(project, mod);
        new Thread(files.Poll) { IsBackground = true, Name = "Mod project files" }.Start();
    }

    private static bool Same(FileInfo first, FileInfo second)
    {
        return first.Length == second.Length && first.LastWriteTimeUtc == second.LastWriteTimeUtc &&
               first.FullName == second.FullName;
    }

    private static List<string> Differences(Dictionary<string, FileInfo> before, Dictionary<string, FileInfo> after)
    {
        var changed = new List<string>();
        foreach (KeyValuePair<string, FileInfo> file in after)
            if (!before.TryGetValue(file.Key, out FileInfo old) || !Same(old, file.Value))
                changed.Add(file.Key);
        foreach (string path in before.Keys)
            if (!after.ContainsKey(path))
                changed.Add(path);
        changed.Sort(StringComparer.Ordinal);
        return changed;
    }

    private void Poll()
    {
        while (true)
        {
            Thread.Sleep(PollMilliseconds);
            try
            {
                Check();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Log.Warn("arcloader", "Could not read the mod project: " + error.Message);
            }
        }
    }

    private void Check()
    {
        Dictionary<string, FileInfo> now = Scan();
        bool settled = Differences(_seen, now).Count == 0;
        _seen = now;
        if (!settled)
            return;
        CheckManifest();
        List<string> changed = Differences(_applied, now);
        if (changed.Count == 0)
            return;
        foreach (string path in changed)
            Copy(path, now);
        _applied = now;
        if (ContentCheck.Run(_mod.RootPath))
            _mod.ReportFilesChanged(changed);
        else
            Log.Warn("arcloader", "Kept the previous files in the game. Fix the file named above and save it again.");
    }

    private void CheckManifest()
    {
        string path = Path.Combine(_project, ManifestName);
        if (!File.Exists(path))
            return;
        string text = File.ReadAllText(path);
        if (text == _manifest)
            return;
        _manifest = text;
        GameRestart.Request(ManifestName + " changed");
    }

    private Dictionary<string, FileInfo> Scan()
    {
        var files = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
        foreach (string root in s_roots)
        {
            string start = Path.Combine(_project, root);
            foreach (string folder in s_folders)
            {
                var directory = new DirectoryInfo(Path.Combine(start, folder));
                if (!directory.Exists)
                    continue;
                foreach (FileInfo file in directory.EnumerateFiles("*", SearchOption.AllDirectories))
                    files[Path.GetRelativePath(start, file.FullName).Replace('\\', '/')] = file;
            }
        }

        return files;
    }

    private void Copy(string path, Dictionary<string, FileInfo> files)
    {
        string target = Path.Combine(_mod.RootPath, path);
        if (files.TryGetValue(path, out FileInfo source))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            source.CopyTo(target, true);
        }
        else
            File.Delete(target);
    }
}
