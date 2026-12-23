using System;
using System.Collections.Generic;
using System.IO;
using Arc.Loader;

namespace Arc.Host.Tests;

public sealed class LibraryLoadingTests : IDisposable
{
    private static readonly string s_fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("arc-library-test-");

    private ModEntry Mod(string id, string name, params string[] helpers)
    {
        string folder = _root.CreateSubdirectory(id).FullName;
        foreach (string file in helpers)
            File.Copy(Path.Combine(s_fixtures, file), Path.Combine(folder, file));
        File.Copy(Path.Combine(s_fixtures, name), Path.Combine(folder, name));
        return Entry(id, name, folder);
    }

    private static ModEntry Entry(string id, string name, string folder)
    {
        return new ModEntry
        {
            Manifest = new Manifest { Id = id, Assembly = name },
            Folder = folder,
            Assembly = File.ReadAllBytes(Path.Combine(folder, name))
        };
    }

    private ModAssemblies Resolve(params ModEntry[] entries)
    {
        return new ModAssemblies(_root.FullName, new List<ModEntry>(entries), "ConsolesForeverServer");
    }

    [Fact]
    public void LoadsAConsumerAndItsDependencies()
    {
        ModEntry consumer = Entry("consumer", "Arc.Tests.Consumer.dll", s_fixtures);
        ModAssemblies assemblies = Resolve(consumer);
        GameContext context = new(_root.FullName);
        assemblies.Register(context);
        var assembly = context.LoadFromAssemblyName(assemblies.Identity("consumer"));
        var uses = assembly.GetType("Arc.Tests.Consumer.Uses", true);
        Assert.Equal(0, uses.GetMethod("Touch").Invoke(null, null));
    }

    [Fact]
    public void ReportsTheModAndItsMissingTransitiveDependency()
    {
        ModEntry consumer = Mod("consumer", "Arc.Tests.Consumer.dll", "Arc.Tests.Mod.dll");
        var error = Assert.Throws<LoadException>(() => Resolve(consumer));
        Assert.Contains("consumer", error.Message);
        Assert.Contains("Arc.Tests.Target.dll", error.Message);
    }

    [Fact]
    public void RejectsMultipleModsWithTheSameAssemblyIdentity()
    {
        var first = Mod("first", "Arc.Tests.Target.dll");
        var second = Mod("second", "Arc.Tests.Target.dll");
        var error = Assert.Throws<LoadException>(() => Resolve(first, second));
        Assert.Contains("first", error.Message);
        Assert.Contains("second", error.Message);
    }

    [Fact]
    public void AcceptsIdenticalLibrariesAndRejectsConflictingCopiesInEitherOrder()
    {
        var first = Mod("first", "Arc.Tests.Mod.dll", "Arc.Tests.Target.dll");
        var second = Mod("second", "Arc.Tests.BadRedirect.dll", "Arc.Tests.Target.dll");
        Resolve(first, second);
        File.AppendAllText(Path.Combine(second.Folder, "Arc.Tests.Target.dll"), "another build");
        foreach (var order in new[] { new[] { first, second }, new[] { second, first } })
        {
            var error = Assert.Throws<LoadException>(() => Resolve(order));
            Assert.Contains("first", error.Message);
            Assert.Contains("second", error.Message);
            Assert.Contains("Arc.Tests.Target", error.Message);
        }
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
