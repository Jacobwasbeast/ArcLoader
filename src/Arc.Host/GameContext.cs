using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Arc;
using Arc.Loader;
using Arc.Mixin;

namespace Arc.Host;

public sealed class GameContext : AssemblyLoadContext
{
    private readonly string _gameDir;

    private readonly Dictionary<string, byte[]> _inMemory =
        new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, string> _files =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public GameContext(string gameDir) : base("arc-game", false)
    {
        _gameDir = gameDir;
    }

    public void AddImage(string name, byte[] image)
    {
        _inMemory[name] = image;
    }

    public void AddFile(string name, string path)
    {
        _files[name] = path;
    }

    protected override Assembly Load(AssemblyName name)
    {
        if (name.Name == "Arc.Runtime")
            return null;
        if (_inMemory.TryGetValue(name.Name, out byte[] image))
            return LoadFromStream(new MemoryStream(image));
        if (_files.TryGetValue(name.Name, out string file))
            return LoadFromAssemblyPath(Path.GetFullPath(file));
        string local = Path.Combine(_gameDir, name.Name + ".dll");
        if (File.Exists(local))
            return LoadFromAssemblyPath(Path.GetFullPath(local));
        return null;
    }

    protected override IntPtr LoadUnmanagedDll(string name)
    {
        string[] candidates = { name, name + ".dll", "lib" + name + ".so", "lib" + name + ".dylib", name + ".so", };
        for (int i = 0; i < candidates.Length; ++i)
        {
            string path = Path.Combine(_gameDir, candidates[i]);
            if (File.Exists(path) && NativeLibrary.TryLoad(path, out IntPtr library))
                return library;
            string rid = Path.Combine(_gameDir, "runtimes", RuntimeInformation.RuntimeIdentifier, "native",
                candidates[i]);
            if (File.Exists(rid) && NativeLibrary.TryLoad(rid, out library))
                return library;
        }

        return IntPtr.Zero;
    }
}
