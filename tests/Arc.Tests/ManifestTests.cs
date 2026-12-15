using System.Collections.Generic;
using Arc.Loader;

namespace Arc.Tests;

public sealed class ManifestTests
{
    [Fact]
    public void ParsesFabricStyleFields()
    {
        Manifest m = Manifest.Parse("{\"schemaVersion\":1,\"id\":\"demo\",\"version\":\"1.0.0\",\"assembly\":\"Demo.dll\",\"authors\":[\"Ann\",{\"name\":\"Bob\"}],"
                                    + "\"environment\":\"client\",\"entrypoints\":{\"main\":[\"Demo.Main\"],\"client\":[{\"value\":\"Demo.Client\"}]}}", "demo");
        Assert.Equal(new[] { "Ann", "Bob" }, m.Authors);
        Assert.Equal("client", m.Environment);
        Assert.Equal(2, m.Entrypoints.Count);
        Assert.Equal("main", m.Entrypoints[0].Key);
        Assert.Equal("Demo.Main", m.Entrypoints[0].Value);
        Assert.Equal("client", m.Entrypoints[1].Key);
        Assert.Equal("Demo.Client", m.Entrypoints[1].Value);
        Assert.True(m.RunsIn(false));
        Assert.False(m.RunsIn(true));
    }

    [Fact]
    public void RejectsBadFabricStyleFields()
    {
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"schemaVersion\":2,\"id\":\"a\",\"version\":\"1.0.0\"}", "x"));
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"environment\":\"both\"}", "x"));
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"entrypoints\":{\"main\":[\"A.B\"]}}", "x"));
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"assembly\":\"A.dll\",\"entrypoints\":{\"main\":\"A.B\"}}", "x"));
    }

    [Fact]
    public void ReadsIconPathsInsideTheModFolder()
    {
        Assert.Equal("assets/demo/icon.png", Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":\"assets/demo/icon.png\"}", "x").Icon);
        Assert.Null(Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\"}", "x").Icon);
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":\"../icon.png\"}", "x"));
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":\"/icon.png\"}", "x"));
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":\"icon.jpg\"}", "x"));
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":7}", "x"));
    }

    [Fact]
    public void PlannerSkipsOtherSideModsAndPrefersBuiltIns()
    {
        ModEntry client = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"c\",\"version\":\"1.0.0\",\"environment\":\"client\"}", "c"), Folder = "c" };
        ModEntry any = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"any\",\"version\":\"1.0.0\"}", "any"), Folder = "any" };
        LoadPlan server = Planner.Plan(new List<ModEntry>(), new List<ModEntry> { client, any }, "pc", new List<string>(), true);
        Assert.True(server.Ok);
        Assert.DoesNotContain(server.Mods, e => e.Manifest.Id == "c");
        Assert.Contains(server.Mods, e => e.Manifest.Id == "any");
        LoadPlan onClient = Planner.Plan(new List<ModEntry>(), new List<ModEntry> { client, any }, "pc", new List<string>(), false);
        Assert.Contains(onClient.Mods, e => e.Manifest.Id == "c");

        ModEntry bundled = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"api\",\"version\":\"1.0.0\"}", "b"), Folder = "bundled", BuiltIn = true };
        ModEntry installed = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"api\",\"version\":\"1.0.0\"}", "i"), Folder = "mods/api" };
        LoadPlan both = Planner.Plan(new List<ModEntry> { bundled }, new List<ModEntry> { installed }, "wiiu", new List<string>());
        Assert.True(both.Ok);
        Assert.Single(both.Mods);
        Assert.Equal("bundled", both.Mods[0].Folder);
        Assert.Single(both.Warnings);
    }
}
