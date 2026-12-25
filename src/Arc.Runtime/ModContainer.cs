using System;
using System.Collections.Generic;
using System.IO;

namespace Arc;

public sealed class ModContainer
{
    internal ModContainer(ModMetadata metadata, string rootPath)
    {
        Metadata = metadata;
        RootPath = rootPath ?? "";
    }

    public ModMetadata Metadata { get; }
    public string RootPath { get; }
    public ModContainer Parent => string.IsNullOrEmpty(ParentId) ? null : ModLoader.Find(ParentId);
    internal string ParentId { get; set; }
    internal List<KeyValuePair<string, object>> Entrypoints { get; } = new List<KeyValuePair<string, object>>();

    public event Action<List<string>> FilesChanged;

    internal void ReportFilesChanged(List<string> paths)
    {
        FilesChanged?.Invoke(paths);
    }

    public string FindPath(string path)
    {
        if (string.IsNullOrEmpty(path) || path[0] == '/' || path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0)
            throw new ArgumentException("Give a path inside the mod folder, separated by /", nameof(path));
        string[] parts = path.Split('/');
        for (int i = 0; i < parts.Length; ++i)
            if (parts[i] == "..")
                throw new ArgumentException("The path must stay inside the mod folder", nameof(path));
        string full = RootPath + "/" + path;
        return File.Exists(full) || Directory.Exists(full) ? full : null;
    }
}
