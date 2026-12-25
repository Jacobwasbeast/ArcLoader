using System.Collections.Generic;
using Arc.Loader;

namespace Arc.Tests;

public sealed class ManifestTests
{
    [Fact]
    public void ParsesModMetadata()
    {
        Manifest m = Manifest.Parse(
            "{\"schemaVersion\":1,\"id\":\"demo\",\"version\":\"1.0.0\",\"assembly\":\"Demo.dll\",\"authors\":[\"Ann\",{\"name\":\"Bob\",\"contact\":{\"email\":\"bob@example.test\"}}],"
            + "\"environment\":\"client\",\"entrypoints\":{\"main\":[\"Demo.Main\"],\"client\":[{\"value\":\"Demo.Client\"}]}}",
            "demo");
        Assert.Equal(new[] { "Ann", "Bob" }, m.Authors.ConvertAll(person => person.Name));
        Assert.Equal("bob@example.test", m.Authors[1].Contact["email"]);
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
    public void KeepsDetailsOtherModsCanRead()
    {
        Manifest m = Manifest.Parse(
            "{\"id\":\"demo\",\"version\":\"1.0.0\",\"license\":\"MIT\",\"contact\":{\"homepage\":\"https://example.test\","
            + "\"issues\":\"https://example.test/issues\"},"
            + "\"custom\":{\"menu\":{\"title\":\"A \\\"big\\\"\\none\",\"sizes\":[1,2.5,-300000],\"on\":true}}}", "demo");
        Assert.Equal("MIT", m.License);
        Assert.Equal("homepage\thttps://example.test\nissues\thttps://example.test/issues", m.ContactText());
        Assert.Equal("{\"menu\":{\"title\":\"A \\\"big\\\"\\u000aone\",\"sizes\":[1,2.5,-300000],\"on\":true}}", m.Custom);
        Assert.Throws<LoadException>(() =>
            Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"contact\":{\"homepage\":\"two\\nlines\"}}", "x"));
    }

    [Fact]
    public void RejectsInvalidMetadata()
    {
        Assert.Throws<LoadException>(() =>
            Manifest.Parse("{\"schemaVersion\":2,\"id\":\"a\",\"version\":\"1.0.0\"}", "x"));
        Assert.Throws<LoadException>(() =>
            Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"environment\":\"both\"}", "x"));
        Assert.Throws<LoadException>(() =>
            Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"entrypoints\":{\"main\":[\"A.B\"]}}", "x"));
        Assert.Throws<LoadException>(() =>
            Manifest.Parse(
                "{\"id\":\"a\",\"version\":\"1.0.0\",\"assembly\":\"A.dll\",\"entrypoints\":{\"main\":\"A.B\"}}", "x"));
    }

    [Theory]
    [InlineData("\"dependz\":{\"missing\":\"*\"}", "dependz")]
    [InlineData("\"id\":\"other\"", "id")]
    [InlineData("\"depends\":{\"api\":\"*\",\"api\":\"1\"}", "api")]
    [InlineData("\"depends\":null", "depends")]
    [InlineData("\"depends\":{\"api\":[]}", "depends.api")]
    [InlineData("\"provides\":[\"demo\"]", "provides")]
    [InlineData("\"provides\":[\"storage\",\"storage\"]", "provides[1]")]
    [InlineData("\"provides\":[\"A\"]", "provides[0]")]
    [InlineData("\"platforms\":[]", "platforms")]
    [InlineData("\"platforms\":[\"pc\",\"pc\"]", "platforms[1]")]
    [InlineData("\"entrypoints\":{\"\":[\"A\"]}", "entrypoints")]
    [InlineData("\"entrypoints\":{\"main\":[{\"value\":\"A\",\"adapter\":\"bad\"}]}", "adapter")]
    [InlineData("\"schemaVersion\":1e", "line")]
    [InlineData("\"schemaVersion\":01", "line")]
    [InlineData("\"schemaVersion\":null", "schemaVersion")]
    [InlineData("\"assembly\":\"null\\u0000.dll\"", "assembly")]
    public void ReportsTheManifestAndInvalidField(string field, string error)
    {
        LoadException failure = Assert.Throws<LoadException>(() =>
            Manifest.Parse("{\"id\":\"demo\",\"version\":\"1.0.0\"," + field + "}", "demo/arc.mod.json"));
        Assert.Contains("demo/arc.mod.json", failure.Message);
        Assert.Contains(error, failure.Message);
    }

    [Theory]
    [InlineData("fe5302aa", true)]
    [InlineData("fe5302aa-modified", false)]
    [InlineData("c8123410-modified", true)]
    [InlineData("fe5302", false)]
    [InlineData(null, false)]
    public void ChecksTheGameBuildBeforeSelectingMods(string build, bool accepted)
    {
        ModEntry mod = new ModEntry
        {
            Manifest = Manifest.Parse("""
                {"id":"probe","version":"1.0.0","gameBuilds":["fe5302aa","c8123410-modified"]}
                """, "probe/arc.mod.json"),
            Folder = "probe"
        };
        LoadPlan plan = Planner.Plan(new List<ModEntry>(), new List<ModEntry> { mod }, "pc",
            new List<string>(), gameBuild: build);
        Assert.Equal(accepted, plan.Ok);
        if (accepted)
            Assert.Same(mod, Assert.Single(plan.Mods));
        else
        {
            Assert.Empty(plan.Mods);
            string message = Assert.Single(plan.Errors);
            Assert.Contains("probe", message);
            Assert.Contains("fe5302aa", message);
            Assert.Contains(build ?? "no build ID", message);
        }
    }

    [Theory]
    [InlineData("depends", ">=0.1.0 <0.2.0", "0.1.4", true)]
    [InlineData("depends", ">=0.1.0 <0.2.0", "0.2.0", false)]
    [InlineData("breaks", "<0.1.2", "0.1.1", false)]
    [InlineData("breaks", "<0.1.2", "0.1.2", true)]
    public void ChecksTheGameVersion(string rule, string range, string version, bool accepted)
    {
        ModEntry mod = new ModEntry
        {
            Manifest = Manifest.Parse("{\"id\":\"probe\",\"version\":\"1.0.0\",\"" + rule +
                                      "\":{\"consolesforever\":\"" + range + "\"}}", "probe/arc.mod.json"),
            Folder = "probe"
        };
        LoadPlan plan = Planner.Plan(BuiltInMods.Create(ArcVersion.Value, version), new List<ModEntry> { mod }, "pc",
            new List<string>());
        Assert.Equal(accepted, plan.Ok);
        if (accepted)
            Assert.Same(mod, plan.Mods[^1]);
        else
            Assert.Contains(version, Assert.Single(plan.Errors));
    }

    [Fact]
    public void AcceptsDataOnlyModsAndExtensionMetadata()
    {
        Manifest mod = Manifest.Parse("""
            {"id":"my-data","version":"1.0.0","custom":{"example":{"setting":true}}}
            """, "my-data/arc.mod.json");
        Assert.Null(mod.Assembly);
        Assert.Empty(mod.Entrypoints);
    }

    [Fact]
    public void ReadsIconPathsInsideTheModFolder()
    {
        Assert.Equal("assets/demo/icon.png",
            Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":\"assets/demo/icon.png\"}", "x").Icon);
        Assert.Null(Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\"}", "x").Icon);
        Assert.Throws<LoadException>(() =>
            Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":\"../icon.png\"}", "x"));
        Assert.Throws<LoadException>(() =>
            Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":\"/icon.png\"}", "x"));
        Assert.Throws<LoadException>(() =>
            Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":\"icon.jpg\"}", "x"));
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"icon\":7}", "x"));
    }

    [Fact]
    public void PlannerSkipsOtherSideModsAndPrefersBuiltIns()
    {
        ModEntry client = new ModEntry
        {
            Manifest = Manifest.Parse("{\"id\":\"c\",\"version\":\"1.0.0\",\"environment\":\"client\"}", "c"),
            Folder = "c"
        };
        ModEntry any = new ModEntry
        {
            Manifest = Manifest.Parse("{\"id\":\"any\",\"version\":\"1.0.0\"}", "any"),
            Folder = "any"
        };
        LoadPlan server = Planner.Plan(new List<ModEntry>(), new List<ModEntry> { client, any }, "pc",
            new List<string>(), true);
        Assert.True(server.Ok);
        Assert.DoesNotContain(server.Mods, e => e.Manifest.Id == "c");
        Assert.Contains(server.Mods, e => e.Manifest.Id == "any");
        LoadPlan onClient = Planner.Plan(new List<ModEntry>(), new List<ModEntry> { client, any }, "pc",
            new List<string>(), false);
        Assert.Contains(onClient.Mods, e => e.Manifest.Id == "c");

        ModEntry bundled = new ModEntry
        {
            Manifest = Manifest.Parse("{\"id\":\"api\",\"version\":\"1.0.0\"}", "b"),
            Folder = "bundled",
            BuiltIn = true
        };
        ModEntry installed = new ModEntry
        {
            Manifest = Manifest.Parse("{\"id\":\"api\",\"version\":\"1.0.0\"}", "i"),
            Folder = "mods/api"
        };
        LoadPlan both = Planner.Plan(new List<ModEntry> { bundled }, new List<ModEntry> { installed }, "wiiu",
            new List<string>());
        Assert.True(both.Ok);
        Assert.Single(both.Mods);
        Assert.Equal("bundled", both.Mods[0].Folder);
        Assert.Single(both.Warnings);
    }

    private static LoadPlan Install(string rules, string version, string secondRules = "")
    {
        ModEntry first = new ModEntry
        {
            Manifest = Manifest.Parse("{\"id\":\"alpha\",\"version\":\"1.0.0\"," + rules + "}", "alpha"),
            Folder = "alpha"
        };
        List<ModEntry> installed = new List<ModEntry> { first };
        if (version != null)
            installed.Add(new ModEntry
            {
                Manifest = Manifest.Parse("{\"id\":\"bravo\",\"version\":\"" + version + "\"" + secondRules + "}",
                    "bravo"),
                Folder = "bravo"
            });
        return Planner.Plan(new List<ModEntry>(), installed, "pc", new List<string>());
    }

    [Fact]
    public void LoadsTheProviderOnceBeforeConsumersOfItsAliases()
    {
        LoadPlan plan = Install("\"depends\":{\"storage\":\">=2\",\"other\":\"*\",\"bravo\":\"*\"}", "2.1.0",
            ",\"provides\":[\"storage\",\"other\"]");
        Assert.True(plan.Ok);
        Assert.Equal(new[] { "bravo", "alpha" }, plan.Mods.ConvertAll(entry => entry.Manifest.Id));
    }

    [Theory]
    [InlineData("\"depends\":{\"storage\":\">=2\"}", "provided by bravo")]
    [InlineData("\"breaks\":{\"storage\":\"1.x\"}", "provided by bravo")]
    [InlineData("\"provides\":[\"storage\"]", "claimed by both alpha")]
    [InlineData("\"provides\":[\"bravo\"]", "claimed by both bravo")]
    public void ReportsTheOwnerOfAnIncompatibleOrAmbiguousAlias(string rule, string failure)
    {
        LoadPlan plan = Install(rule, "1.2.0", ",\"provides\":[\"storage\"]");
        Assert.Contains(failure, Assert.Single(plan.Errors));
        Assert.Empty(plan.Mods);
    }

    [Fact]
    public void ReportsCyclesWithTheNamesOfTheInstalledMods()
    {
        LoadPlan plan = Install("\"depends\":{\"storage\":\"*\"}", "1.0.0",
            ",\"provides\":[\"storage\"],\"depends\":{\"alpha\":\"*\"}");
        Assert.Contains("alpha -> bravo -> alpha", Assert.Single(plan.Errors));
    }

    [Fact]
    public void SuggestionsCannotPreventLaunchOrCreateAnOrderingCycle()
    {
        LoadPlan plan = Install("\"suggests\":{\"bravo\":\">=2.0.0\"}", "1.0.0", ",\"suggests\":{\"alpha\":\"*\"}");
        Assert.True(plan.Ok);
        Assert.Single(plan.Warnings);
        Assert.Equal(new[] { "alpha", "bravo" }, plan.Mods.ConvertAll(entry => entry.Manifest.Id));
        Assert.Empty(Install("\"suggests\":{\"bravo\":\"*\"}", null).Warnings);
        Assert.Single(Install("\"recommends\":{\"bravo\":\"*\"}", null).Warnings);
    }

    [Fact]
    public void KnownIncompatibilitiesStopLaunchWhileConflictsWarn()
    {
        LoadPlan blocked = Install("\"breaks\":{\"bravo\":[\"1.x\",\"3.1.*\"]}", "3.1.2");
        Assert.False(blocked.Ok);
        Assert.Contains("alpha is incompatible with bravo", Assert.Single(blocked.Errors));
        Assert.Empty(blocked.Mods);
        Assert.True(Install("\"breaks\":{\"bravo\":\"1.x\"}", "2.0.0").Ok);
        LoadPlan conflict = Install("\"conflicts\":{\"bravo\":\"1.x\"}", "1.7.0");
        Assert.True(conflict.Ok);
        Assert.Single(conflict.Warnings);
    }

    [Theory]
    [InlineData(">=1.0.0-rc.10", "1.0.0-rc.2", false)]
    [InlineData(">=1.0.0-rc.2 <1.0.0", "1.0.0-rc.10+linux-2", true)]
    [InlineData("=1.2.3", "1.2.3+test-build", true)]
    [InlineData("^0.0.3", "0.0.4", false)]
    [InlineData("1.2.* || >=2.1 <3", "2.2.7", true)]
    [InlineData("1.2.* || >=2.1 <3", "1.3.0", false)]
    public void SelectsSupportedDependencyReleases(string range, string version, bool expected)
    {
        LoadPlan plan = Install("\"depends\":{\"bravo\":\"" + range + "\"}", version);
        Assert.Equal(expected, plan.Ok);
        if (expected)
            Assert.Equal("bravo", plan.Mods[0].Manifest.Id);
        else
            Assert.Contains("alpha needs bravo", Assert.Single(plan.Errors));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2.3 || ")]
    [InlineData("1.0.0-rc.01")]
    [InlineData("1.0.0+")]
    [InlineData(">=1.x")]
    public void InvalidRequirementsPointToTheOffendingMod(string range)
    {
        LoadException error =
            Assert.Throws<LoadException>(() => Install("\"depends\":{\"bravo\":\"" + range + "\"}", "1.0.0"));
        Assert.Contains("alpha", error.Message);
        Assert.Contains("bravo", error.Message);
    }
}
