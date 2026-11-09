using System.Collections.Generic;

namespace Arc.Loader;

public sealed class DiskFiles : IModFiles
{
    public List<string> Directories(string path)
    {
        List<string> result = new List<string>();
        foreach (string d in System.IO.Directory.GetDirectories(path))
            result.Add(d.Replace('\\', '/'));
        return result;
    }

    public bool Exists(string path)
    {
        return System.IO.File.Exists(path) || System.IO.Directory.Exists(path);
    }

    public byte[] Read(string path)
    {
        return System.IO.File.ReadAllBytes(path);
    }
}
