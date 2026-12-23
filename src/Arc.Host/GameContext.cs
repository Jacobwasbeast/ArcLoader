using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Arc;
using Arc.Loader;
using Arc.Mixin;

namespace Arc.Host;

public sealed class GameContext : AssemblyLoadContext
{
    private readonly string _gameDir;
    private readonly ConcurrentDictionary<string, Lazy<IntPtr>> _handles = new(LibraryFiles.Names);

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
        string path = NativeLibraries.Find(_gameDir, name);
        return path == null ? IntPtr.Zero : LoadNative(path);
    }

    internal IntPtr LoadNative(string path)
    {
        return _handles.GetOrAdd(path, static file => new Lazy<IntPtr>(() => NativeLibraries.Load(file))).Value;
    }
}
