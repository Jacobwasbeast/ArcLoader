using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Arc.Loader;

namespace Arc.Host;

internal sealed class NativeLibraries
{
    private readonly string _gameDir;
    private readonly Dictionary<string, (string Owner, string Path)> _selected = new(LibraryFiles.Names);
    private readonly Dictionary<string, HashSet<string>> _imports = new(StringComparer.OrdinalIgnoreCase);

    public NativeLibraries(string gameDir)
    {
        _gameDir = gameDir;
    }

    public void Register(ModAssembly source)
    {
        foreach (string name in source.NativeImports)
        {
            string folder = Path.GetDirectoryName(source.FilePath);
            string path = Find(folder, name);
            if (path == null)
                continue;

            string game = Find(_gameDir, name);
            if (game != null)
                _selected.TryAdd(name, ("game", game));
            if (!_selected.TryAdd(name, (source.Owner, path)))
            {
                var previous = _selected[name];
                if (!LibraryFiles.Same(previous.Path, path))
                    throw new LoadException("Conflicting native library " + name + " for " + RuntimeInformation.RuntimeIdentifier +
                                            ": " + previous.Owner + " supplies " + previous.Path + " and " + source.Owner +
                                            " supplies " + path + ". Use identical libraries or distinct import names.");
            }

            string assembly = source.Identity.Name;
            if (!_imports.TryGetValue(assembly, out HashSet<string> imports))
                _imports.Add(assembly, imports = new HashSet<string>(LibraryFiles.Names));
            imports.Add(name);
            Log.Info("arcloader", "Native dependency " + source.Owner + " (" + assembly + ") " + name +
                                  " for " + RuntimeInformation.RuntimeIdentifier + ": " + _selected[name].Path);
        }
    }

    public void Install(GameContext context)
    {
        if (_imports.Count != 0)
            context.ResolvingUnmanagedDll += (assembly, name) => Resolve(context, assembly, name);
    }

    private IntPtr Resolve(GameContext context, Assembly assembly, string name)
    {
        if (!_imports.TryGetValue(assembly.GetName().Name, out HashSet<string> imports) || !imports.Contains(name))
            return IntPtr.Zero;
        return context.LoadNative(_selected[name].Path);
    }

    public static IntPtr Load(string path)
    {
        try
        {
            IntPtr handle = NativeLibrary.Load(path);
            Log.Info("arcloader", "Loaded native library " + path);
            return handle;
        }
        catch (Exception error) when (error is DllNotFoundException or BadImageFormatException or FileLoadException)
        {
            throw new DllNotFoundException("Cannot load " + path + " for " + RuntimeInformation.RuntimeIdentifier +
                                           ". Check the library architecture and its native dependencies. " + error.Message, error);
        }
    }

    public static string Remedy(Exception error)
    {
        string runtime = RuntimeInformation.RuntimeIdentifier;
        for (Exception cause = error; cause != null; cause = cause.InnerException)
        {
            if (cause is DllNotFoundException)
                return "Install the " + runtime + " library and its dependencies. Package private libraries in runtimes/" +
                       runtime + "/native next to the mod assembly.";
            if (cause is EntryPointNotFoundException)
                return "Check that the " + runtime + " library exports the requested function and matches the mod version.";
        }
        return null;
    }

    private static bool IsName(string name)
    {
        return !string.IsNullOrEmpty(name) && name != "." && name != ".." && name.AsSpan().IndexOfAny('/', '\\', ':') < 0;
    }

    public static string Find(string folder, string name)
    {
        if (!IsName(name))
            return null;
        return FindIn(folder, name) ??
               FindIn(Path.Combine(folder, "runtimes", RuntimeInformation.RuntimeIdentifier, "native"), name);
    }

    private static string FindIn(string folder, string name)
    {
        foreach (string file in Candidates(name))
        {
            string path = Path.Combine(folder, file);
            if (File.Exists(path))
                return Path.GetFullPath(path);
        }
        return null;
    }

    private static IEnumerable<string> Candidates(string name)
    {
        if (OperatingSystem.IsWindows())
        {
            yield return name;
            if (!name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                yield return name + ".dll";
            yield break;
        }

        string suffix = OperatingSystem.IsMacOS() ? ".dylib" : ".so";
        if (!name.EndsWith(suffix, StringComparison.Ordinal) && !name.Contains(suffix + ".", StringComparison.Ordinal))
        {
            yield return name + suffix;
            yield return "lib" + name + suffix;
        }
        yield return name;
        yield return "lib" + name;
    }
}
