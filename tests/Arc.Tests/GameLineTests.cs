using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Arc.Loader;

namespace Arc.Tests;

public sealed class GameLineTests
{
    private static byte[] BuiltAgainst(string gameVersion)
    {
        var metadata = new MetadataBuilder();
        metadata.AddModule(0, metadata.GetOrAddString("Probe.dll"), metadata.GetOrAddGuid(Guid.Empty), default,
            default);
        metadata.AddAssembly(metadata.GetOrAddString("Probe"), new System.Version(1, 0, 0, 0), default, default, 0,
            AssemblyHashAlgorithm.None);
        metadata.AddTypeDefinition(0, default, metadata.GetOrAddString("<Module>"), default,
            MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1));
        foreach ((string name, string version) in new[]
                     { ("System.Runtime", "10.0.0.0"), ("ConsolesForever.Common", gameVersion) })
            metadata.AddAssemblyReference(metadata.GetOrAddString(name), new System.Version(version), default, default,
                default, default);
        var image = new BlobBuilder();
        new ManagedPEBuilder(new PEHeaderBuilder(), new MetadataRootBuilder(metadata), new BlobBuilder())
            .Serialize(image);
        return image.ToArray();
    }

    private static LoadPlan Plan(string running, string depends, byte[] assembly = null)
    {
        ModEntry mod = new ModEntry
        {
            Manifest = Manifest.Parse("{\"id\":\"probe\",\"version\":\"2.0.0\"" + depends + "}", "probe/arc.mod.json"),
            Folder = "probe",
            Assembly = assembly
        };
        return Planner.Plan(BuiltInMods.Create(ArcVersion.Value, running), new List<ModEntry> { mod }, "pc",
            new List<string>());
    }

    [Theory]
    [InlineData("1.0.0.0", "1.16.4", null)]
    [InlineData("1.0.0.0", "1.19.0", "1.16")]
    [InlineData("1.16.0.0", "1.16.4", null)]
    [InlineData("1.16.0.0", "1.19.2", "1.16")]
    [InlineData("1.19.0.0", "1.19.2", null)]
    [InlineData("1.19.0.0", "1.21.0", "1.19")]
    [InlineData("1.9.0.0", "1.21.0", "1.16")]
    [InlineData("1.21.0.0", "1.19.0", null)]
    public void ComparesTheGameAModWasBuiltAgainst(string built, string running, string older)
    {
        LoadPlan plan = Plan(running, "", BuiltAgainst(built));
        Assert.True(plan.Ok, string.Join("\n", plan.Errors));
        Assert.Equal(older, plan.Mods[^1].OlderGameVersion);
        if (older == null)
            Assert.Empty(plan.Warnings);
        else
            Assert.Contains("probe 2.0.0 was made for Consoles Forever " + older, Assert.Single(plan.Warnings));
    }

    [Theory]
    [InlineData(">=0.1.0", "1.16")]
    [InlineData(">=1.16.2 <1.20", "1.16")]
    [InlineData("1.19.x || 1.17.*", "1.17")]
    [InlineData(">=1.19.0", null)]
    [InlineData("*", null)]
    public void UsesTheManifestOfAModWithoutCode(string range, string older)
    {
        LoadPlan plan = Plan("1.19.0", ",\"depends\":{\"consolesforever\":\"" + range + "\"}");
        Assert.True(plan.Ok, string.Join("\n", plan.Errors));
        Assert.Equal(older, plan.Mods[^1].OlderGameVersion);
    }

    [Fact]
    public void AnUnreadableOrUnmarkedModIsNotReported()
    {
        Assert.Empty(Plan("1.19.0", "").Warnings);
        Assert.Empty(Plan("1.19.0", "", new byte[] { 1, 2, 3 }).Warnings);
    }
}
