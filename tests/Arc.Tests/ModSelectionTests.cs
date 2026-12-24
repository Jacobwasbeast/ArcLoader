using System.Collections.Generic;
using Arc.Loader;

namespace Arc.Tests;

public sealed class ModSelectionTests
{
    private static ModEntry Mod(string id, string version, ModEntry parent = null, string extra = "")
    {
        string folder = (parent == null ? "" : parent.Folder + "/") + "mods/" + id;
        return new ModEntry
        {
            Manifest = Manifest.Parse("{\"id\":\"" + id + "\",\"version\":\"" + version + "\"" + extra + "}", folder),
            Folder = folder,
            Parent = parent
        };
    }

    private static LoadPlan Plan(List<string> disabled, params ModEntry[] mods)
    {
        return Planner.Plan(new List<ModEntry>(), new List<ModEntry>(mods), "pc", new List<string>(),
            disabled: disabled);
    }

    private static string Needs(string id, string range)
    {
        return ",\"depends\":{\"" + id + "\":\"" + range + "\"}";
    }

    [Fact]
    public void AnIncludedLibraryLoadsBeforeItsParent()
    {
        ModEntry packs = Mod("packs", "1.0.0", null, Needs("slots", ">=1.0"));
        ModEntry slots = Mod("slots", "1.2.0", packs);
        LoadPlan plan = Plan(null, packs, slots);
        Assert.True(plan.Ok, string.Join("\n", plan.Errors));
        Assert.Equal(new[] { slots, packs }, plan.Mods);
    }

    [Fact]
    public void TheNewestCopyIsUsed()
    {
        ModEntry a = Mod("a", "1.0.0");
        ModEntry b = Mod("b", "1.0.0");
        ModEntry older = Mod("slots", "1.2.0", a);
        ModEntry newer = Mod("slots", "1.3.0", b);
        ModEntry installed = Mod("slots", "1.1.0");
        Assert.Contains(newer, Plan(null, a, older, b, newer).Mods);
        LoadPlan replaced = Plan(null, a, older, b, newer, installed);
        Assert.Contains(newer, replaced.Mods);
        Assert.Contains("1.3.0", Assert.Single(replaced.Warnings));
        ModEntry same = Mod("slots", "1.3.0");
        LoadPlan equal = Plan(null, b, newer, same);
        Assert.Contains(same, equal.Mods);
        Assert.Empty(equal.Warnings);
    }

    [Fact]
    public void LibrariesOfAReplacedCopyAreLeftOut()
    {
        ModEntry a = Mod("a", "1.0.0");
        ModEntry old = Mod("slots", "1.0.0", a);
        ModEntry oldHelper = Mod("helper", "1.0.0", old);
        ModEntry installed = Mod("slots", "2.0.0");
        LoadPlan plan = Plan(null, a, old, oldHelper, installed);
        Assert.Equal(new[] { a, installed }, plan.Mods);
    }

    [Fact]
    public void AnIncludedAddOnWaitsForTheModItNeeds()
    {
        ModEntry packs = Mod("packs", "1.0.0");
        ModEntry addon = Mod("packs-slots", "1.0.0", packs, Needs("slots", ">=1.0"));
        ModEntry second = Mod("second", "1.0.0", packs, Needs("packs-slots", "*"));
        LoadPlan alone = Plan(null, packs, addon, second);
        Assert.True(alone.Ok, string.Join("\n", alone.Errors));
        Assert.Equal(new[] { packs }, alone.Mods);
        LoadPlan both = Plan(null, packs, addon, second, Mod("slots", "1.0.0"));
        Assert.Equal(4, both.Mods.Count);
    }

    [Fact]
    public void ARequiredCopyExplainsWhyItWasLeftOut()
    {
        ModEntry packs = Mod("packs", "1.0.0", null, Needs("slots", "*"));
        ModEntry slots = Mod("slots", "1.0.0", packs, Needs("tools", ">=2.0"));
        string error = Assert.Single(Plan(null, packs, slots).Errors);
        Assert.Contains("packs needs slots", error);
        Assert.Contains("needs tools >=2.0", error);
    }

    [Fact]
    public void ATurnedOffModIsNamedByItsDependents()
    {
        List<string> off = new List<string> { "slots" };
        ModEntry slots = Mod("slots", "1.0.0");
        LoadPlan alone = Plan(off, slots, Mod("other", "1.0.0"));
        Assert.True(alone.Ok);
        Assert.DoesNotContain(slots, alone.Mods);
        string error = Assert.Single(Plan(off, slots, Mod("packs", "1.0.0", null, Needs("slots", "*"))).Errors);
        Assert.Contains("turned off", error);
    }
}
