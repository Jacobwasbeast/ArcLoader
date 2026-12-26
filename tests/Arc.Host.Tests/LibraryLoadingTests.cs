using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Arc.Loader;
using Arc.Metadata;

namespace Arc.Host.Tests;

public sealed class LibraryLoadingTests : IDisposable
{
    private const string AbsentSide = "Arc.Tests.Target";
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

    private ModAssemblies ResolveWithoutTarget()
    {
        ModEntry consumer = Mod("consumer", "Arc.Tests.Consumer.dll", "Arc.Tests.Mod.dll");
        return new ModAssemblies(_root.FullName, new List<ModEntry> { consumer }, AbsentSide);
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

    [Theory]
    [InlineData("Hub", "Wanted", false)]
    [InlineData("Shelf`1", "Kept", false)]
    [InlineData("Shelf`1", "Kept", true)]
    public void PreflightNamesTheConsumerOfARemovedField(string owner, string field, bool otherSideAbsent)
    {
        ModAssemblies assemblies = otherSideAbsent
            ? ResolveWithoutTarget()
            : Resolve(Entry("consumer", "Arc.Tests.Consumer.dll", s_fixtures));
        GameContext context = new(_root.FullName);
        assemblies.Register(context);

        const string name = "Arc.Tests.Mod";
        Image target = Image.Read(name, File.ReadAllBytes(Path.Combine(s_fixtures, name + ".dll")));
        Module module = new(target);
        TypeInfo declaring = module.FindType("Arc.Tests.Mod." + owner);
        for (uint row = declaring.FieldStart; row < declaring.FieldEnd; ++row)
            if (module.FieldName(row) == field)
                target.Row(TableId.Field, row)[1] = target.AddString("Renamed");
        context.AddImage(name, target.Write());

        string report = Path.Combine(_root.FullName, "check.json");
        LaunchDiagnostics diagnostics = new(report);
        Assert.False(assemblies.CheckGame(context, new[] { name }, diagnostics));
        diagnostics.Finish(4, false);
        string result = File.ReadAllText(report);
        Assert.Contains("ARC022", result);
        Assert.Contains("consumer", result);
        Assert.Contains("::" + field + " from Arc.Tests.Mod", result);
    }

    [Fact]
    public void PreflightAcceptsSharedGenericsOfTheAbsentSide()
    {
        ModAssemblies assemblies = ResolveWithoutTarget();
        GameContext context = new(_root.FullName);
        assemblies.Register(context);

        string report = Path.Combine(_root.FullName, "check.json");
        LaunchDiagnostics diagnostics = new(report);
        Assert.True(assemblies.CheckGame(context, new[] { "Arc.Tests.Mod" }, diagnostics));
        diagnostics.Finish(0, true);
        Assert.DoesNotContain("ARC0", File.ReadAllText(report));
    }

    [Theory]
    [InlineData(typeof(IModInitializer), true, null)]
    [InlineData(typeof(IClientModInitializer), false, "ARC020")]
    [InlineData(typeof(IDedicatedServerModInitializer), true, "ARC021")]
    public void TracesOnlyTheSelectedOverloadInAHelper(Type contract, bool accepted, string code)
    {
        ModAssemblies assemblies = ResolveWithoutTarget();
        GameContext context = new(_root.FullName);
        assemblies.Register(context);
        Type type = context.LoadFromAssemblyName(assemblies.Identity("consumer")).GetType("Arc.Tests.Consumer.SideConsumer", true);
        string report = Path.Combine(_root.FullName, "check.json");
        var diagnostics = new LaunchDiagnostics(report);
        var references = new SideReferences(AbsentSide, diagnostics, assemblies.Managed, context);

        Assert.Equal(accepted, references.ValidateEntrypoint("consumer", type, contract));
        diagnostics.Finish(accepted ? 0 : 5, true);
        string result = File.ReadAllText(report);
        if (code == null)
        {
            Assert.DoesNotContain("ARC02", result);
            return;
        }
        Assert.Contains(code, result);
        Assert.Contains("Arc.Tests.Mod.dll", result);
        Assert.Contains("DisplayHelper::Read(string)", result);
        Assert.Contains("Arc.Tests.Target.Calculator", result);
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

    [Fact]
    public void ChecksNativeCopiesBesideSharedManagedHelpersBeforeLoadingThem()
    {
        ModEntry first = Mod("red", "Arc.Tests.Mod.dll", "Arc.Tests.Target.dll");
        ModEntry second = Mod("blue", "Arc.Tests.BadRedirect.dll", "Arc.Tests.Target.dll");
        string filename = OperatingSystem.IsWindows() ? "arc_test_counter.dll" :
            OperatingSystem.IsMacOS() ? "libarc_test_counter.dylib" : "libarc_test_counter.so";
        string folder = Path.Combine(second.Folder, "runtimes", RuntimeInformation.RuntimeIdentifier, "native");
        Directory.CreateDirectory(folder);
        string other = Path.Combine(folder, filename);
        File.WriteAllText(Path.Combine(first.Folder, filename), "first native file");
        File.WriteAllText(other, "first native file");
        Resolve(first, second);

        File.WriteAllText(other, "other native file");
        foreach (var order in new[] { new[] { first, second }, new[] { second, first } })
        {
            var error = Assert.Throws<LoadException>(() => Resolve(order));
            Assert.Contains("red", error.Message);
            Assert.Contains("blue", error.Message);
            Assert.Contains("arc_test_counter", error.Message);
            Assert.Contains(RuntimeInformation.RuntimeIdentifier, error.Message);
        }
    }

    [Fact]
    public void AdjacentNativeCopiesTakePriorityOverRuntimeFallbacks()
    {
        ModEntry first = Mod("red", "Arc.Tests.Mod.dll", "Arc.Tests.Target.dll");
        ModEntry second = Mod("blue", "Arc.Tests.BadRedirect.dll", "Arc.Tests.Target.dll");
        string extension = OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";
        string filename = (OperatingSystem.IsWindows() ? "" : "lib") + "arc_test_counter" + extension;
        string fallback = OperatingSystem.IsWindows() ? "arc_test_counter" : "arc_test_counter" + extension;
        foreach (ModEntry entry in new[] { first, second })
        {
            string folder = Path.Combine(entry.Folder, "runtimes", RuntimeInformation.RuntimeIdentifier, "native");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(entry.Folder, filename), "same adjacent library");
            File.WriteAllText(Path.Combine(folder, fallback), entry.Manifest.Id);
        }
        Resolve(first, second);
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
