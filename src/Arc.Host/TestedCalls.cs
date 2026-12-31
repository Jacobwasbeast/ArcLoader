using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Arc.Loader;

namespace Arc.Host;

internal static class TestedCalls
{
    private const string FileName = "tested-calls.txt";
    private const string Code = "ARC037";
    private const string Advice = "See https://github.com/Jacobwasbeast/ArcLoaderAPI/wiki/What-Consoles-Support";
    private const int NamedCalls = 5;

    private static readonly Lazy<HashSet<string>> s_tested = new Lazy<HashSet<string>>(() =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, FileName)).ToHashSet());

    public static int List(string[] mods)
    {
        try
        {
            var errors = new List<string>();
            List<ModEntry> found = Discovery.ReadMods(new DiskFiles(), new List<string>(mods), errors);
            if (errors.Count != 0)
                return InstalledMods.Failed(errors[0]);
            foreach (string name in found.Where(mod => mod.Assembly != null)
                         .SelectMany(mod => Collect(new ModCalls(mod)).Keys).Distinct().Order(StringComparer.Ordinal))
                Console.WriteLine(name);
            return 0;
        }
        catch (Exception error) when (InstalledMods.IsInputError(error))
        {
            return InstalledMods.Failed(error.Message);
        }
    }

    public static void Report(ModEntry mod, string consoles, LaunchDiagnostics diagnostics)
    {
        var calls = new ModCalls(mod);
        Dictionary<string, ModCall> untested = Collect(calls);
        foreach (string name in s_tested.Value)
            untested.Remove(name);
        if (mod.Parent != null)
        {
            ReportLibrary(mod, untested, consoles, diagnostics);
            return;
        }

        foreach ((string name, ModCall first) in untested)
            diagnostics.Warning(Code, name + " is not known to work on " + consoles, Advice, calls.Locate(first));
    }

    private static void ReportLibrary(ModEntry mod, Dictionary<string, ModCall> untested, string consoles,
        LaunchDiagnostics diagnostics)
    {
        if (untested.Count == 0)
            return;
        string names = string.Join(", ", untested.Keys.Order(StringComparer.Ordinal).Take(NamedCalls));
        string rest = untested.Count > NamedCalls ? " and " + (untested.Count - NamedCalls) + " more" : "";
        diagnostics.Warning(Code, mod.Manifest.Id + " uses calls that are not known to work on " + consoles + ": " +
                                  names + rest, Advice, mod.Manifest.Id);
    }

    private static Dictionary<string, ModCall> Collect(ModCalls calls)
    {
        var library = new LibraryCalls(calls.Module);
        var found = new Dictionary<string, ModCall>();
        calls.Visit(call =>
        {
            string name = library.Find(call.Target);
            if (name != null)
                found.TryAdd(name, call);
        });
        return found;
    }
}
