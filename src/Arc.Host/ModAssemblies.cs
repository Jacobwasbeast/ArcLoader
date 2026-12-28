using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Arc.Loader;

namespace Arc.Host;

internal sealed class ModAssemblies
{
    private readonly NativeLibraries _native;
    private readonly string _absentSide;
    private readonly Dictionary<string, ModAssembly> _mods = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModAssembly> _libraries = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _provided = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ModAssembly> _byModId = new();

    public ModAssemblies(string gameDir, List<ModEntry> mods, string absentSide)
    {
        _native = new NativeLibraries(gameDir);
        _absentSide = absentSide;
        _provided.Add(absentSide);
        foreach (string file in Directory.EnumerateFiles(gameDir, "*.dll"))
            _provided.Add(Path.GetFileNameWithoutExtension(file));

        foreach (ModEntry entry in mods)
        {
            if (entry.Assembly == null)
                continue;
            string file = Path.Combine(entry.Folder, entry.Manifest.Assembly);
            ModAssembly mod = ModAssembly.Read(entry.Manifest.Id, file, entry.Assembly);
            string name = mod.Identity.Name;
            if (_provided.Contains(name) || IsRuntime(name))
                throw new LoadException(mod + " uses a game or runtime assembly name. Change AssemblyName.");
            if (!_mods.TryAdd(name, mod))
                throw new LoadException(mod + " and " + _mods[name] +
                                        " use the same assembly name. Change AssemblyName.");
            _byModId.Add(mod.Owner, mod);
        }

        var pending = new Queue<ModAssembly>(_mods.Values);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (pending.TryDequeue(out ModAssembly assembly))
            if (visited.Add(assembly.FilePath))
                Resolve(assembly, pending);
    }

    private static bool IsRuntime(string name)
    {
        try
        {
            AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(name));
            return true;
        }
        catch (Exception error) when (error is IOException or ArgumentException or BadImageFormatException)
        {
            return false;
        }
    }

    private void Resolve(ModAssembly assembly, Queue<ModAssembly> pending)
    {
        _native.Register(assembly);
        string folder = Path.GetDirectoryName(assembly.FilePath);
        foreach (AssemblyName reference in assembly.References)
        {
            string name = reference.Name;
            if (_provided.Contains(name) || IsRuntime(name))
                continue;
            if (string.IsNullOrEmpty(name) || name.AsSpan().IndexOfAny('/', '\\', ':') >= 0)
                throw new LoadException(assembly + " has an invalid assembly reference " + name);
            string path = Path.Combine(folder, name + ".dll");
            if (_mods.TryGetValue(name, out ModAssembly mod))
            {
                CheckIdentity(assembly, reference, mod);
                if (File.Exists(path) && path != mod.FilePath)
                    CheckCopies(mod, ModAssembly.Read(assembly.Owner, path));
                continue;
            }

            if (!File.Exists(path))
                throw new LoadException(assembly + " needs " + reference.FullName + ". Include " + name +
                                        ".dll beside the requesting assembly or install the required mod.");

            ModAssembly library = ModAssembly.Read(assembly.Owner, path);
            CheckIdentity(assembly, reference, library);
            if (!_libraries.TryAdd(name, library))
                CheckCopies(_libraries[name], library);
            pending.Enqueue(library);
        }
    }

    private static void CheckIdentity(ModAssembly requester, AssemblyName reference, ModAssembly library)
    {
        if (!string.Equals(reference.FullName, library.Identity.FullName, StringComparison.OrdinalIgnoreCase))
            throw new LoadException(requester + " needs " + reference.FullName + " but found " + library + ".");
    }

    private static void CheckCopies(ModAssembly first, ModAssembly second)
    {
        if (!LibraryFiles.Same(first.FilePath, second.FilePath))
            throw new LoadException(first + " and " + second + " supply different copies of " + first.Identity.Name +
                                    ". Use the same DLL in both mods.");
    }

    public IEnumerable<ModAssembly> Managed => _mods.Values.Concat(_libraries.Values);

    public IEnumerable<Arc.Metadata.Module> Libraries()
    {
        foreach (ModAssembly library in _libraries.Values)
            yield return library.Metadata;
    }

    public void Register(GameContext context)
    {
        _native.Install(context);
        foreach (ModAssembly mod in _mods.Values)
            context.AddFile(mod.Identity.Name, mod.FilePath);
        foreach (ModAssembly library in _libraries.Values)
        {
            context.AddFile(library.Identity.Name, library.FilePath);
            Log.Info("arcloader", "Resolved library from " + library);
        }
    }

    public bool CheckGame(GameContext context, string[] names, LaunchDiagnostics diagnostics)
    {
        var targets = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase) { "Arc.Runtime" };
        foreach (ModAssembly assembly in Managed)
            if (!GameReferences.Check(assembly, context, targets, _absentSide, diagnostics))
                return false;
        return true;
    }

    public string Owner(string assemblyName)
    {
        return _mods.TryGetValue(assemblyName, out ModAssembly mod) ||
               _libraries.TryGetValue(assemblyName, out mod)
            ? mod.Owner
            : null;
    }

    public AssemblyName Identity(string owner)
    {
        return _byModId[owner].Identity;
    }
}
