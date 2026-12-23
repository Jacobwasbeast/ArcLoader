using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Arc.Loader;

namespace Arc.Tests;

public sealed class SplitWeaveTests
{
    private static readonly string[] sGames = { "Arc.Tests.Target", "Arc.Tests.Extra" };

    private static byte[] Fixture(string name)
    {
        return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".dll"));
    }

    private static WeaveSetResult WeaveWith(string mod)
    {
        LoadPlan plan = new LoadPlan();
        plan.Mods.Add(new ModEntry { Manifest = new Manifest { Id = "split" }, Assembly = Fixture(mod) });
        byte[][] games = new byte[sGames.Length][];
        for (int i = 0; i < sGames.Length; ++i)
            games[i] = Fixture(sGames[i]);
        return Pipeline.WeaveSet(sGames, games, plan);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BundledBuildNamesBothOwnersOfACollidingAssembly(bool reverse)
    {
        LoadPlan plan = new LoadPlan();
        foreach (string id in new[] { "backpack", "storage" })
            plan.Mods.Add(new ModEntry
            {
                Manifest = new Manifest { Id = id, Assembly = id + ".dll" },
                Assembly = Fixture("Arc.Tests.Mod")
            });
        if (reverse)
            plan.Mods.Reverse();

        var result = Pipeline.WeaveBundled("game", Fixture("Arc.Tests.Target"), Array.Empty<string>(), plan,
            new List<ModEntry>());
        string error = Assert.Single(result.Errors);
        Assert.Contains("backpack", error);
        Assert.Contains("storage", error);
        Assert.Contains("Arc.Tests.Mod", error);
    }

    [Fact]
    public void BundledAccessorsRequireSupportFromTheTargetLoader()
    {
        var plan = new LoadPlan();
        plan.Mods.Add(new ModEntry
        {
            Manifest = new Manifest { Id = "arcloader", Version = "0.6.1" },
            BuiltIn = true
        });
        plan.Mods.Add(new ModEntry { Manifest = new Manifest { Id = "widget" }, Assembly = Fixture("Arc.Tests.Mod") });

        var result = Pipeline.WeaveBundled("game", Fixture("Arc.Tests.Target"), Array.Empty<string>(), plan,
            new List<ModEntry>());

        string error = Assert.Single(result.Errors);
        Assert.Contains("widget", error);
        Assert.Contains("UnsafeAccessor", error);
        Assert.Contains("0.6.1", error);
    }

    [Fact]
    public void BundledBuildReservesTheAssembliesIncludedWithTheTarget()
    {
        LoadPlan plan = new LoadPlan();
        plan.Mods.Add(new ModEntry { Manifest = new Manifest { Id = "addon" }, Assembly = Fixture("Arc.Tests.Mod") });
        var result = Pipeline.WeaveBundled("game", Fixture("Arc.Tests.Target"), new[] { "arc.tests.mod" }, plan,
            new List<ModEntry>());
        string error = Assert.Single(result.Errors);
        Assert.Contains("addon", error);
        Assert.Contains("game", error);
        Assert.Contains("Arc.Tests.Mod", error);
    }

    [Fact]
    public void EachMixinLandsInTheAssemblyThatDefinesItsTarget()
    {
        WeaveSetResult result = WeaveWith("Arc.Tests.SplitMod");
        Assert.True(result.Ok, string.Join("\n", result.Errors));
        Assert.Equal(3, result.Injections.Count);
        Assert.Equal(new[] { "Arc.Tests.Target", "Arc.Tests.Extra" }, new[] { result.Assemblies[0].Name, result.Assemblies[1].Name });
        Assert.Single(result.Assemblies[0].ChangedMethods);
        Assert.Equal(2, result.Assemblies[1].ChangedMethods.Count);

        AssemblyLoadContext context = new AssemblyLoadContext("arc-split", true);
        Dictionary<string, Assembly> loaded = new Dictionary<string, Assembly>();
        context.Resolving += (c, name) =>
        {
            if (loaded.TryGetValue(name.Name, out Assembly known))
                return known;
            byte[] image = null;
            for (int i = 0; i < result.Assemblies.Count; ++i)
                if (result.Assemblies[i].Name == name.Name)
                    image = result.Assemblies[i].Image;
            if (image == null && name.Name == "Arc.Tests.SplitMod")
                image = Fixture(name.Name);
            if (image == null)
                return null;
            Assembly a = c.LoadFromStream(new MemoryStream(image));
            loaded[name.Name] = a;
            return a;
        };
        try
        {
            Assembly target = context.LoadFromAssemblyName(new AssemblyName("Arc.Tests.Target"));
            Assembly extra = context.LoadFromAssemblyName(new AssemblyName("Arc.Tests.Extra"));

            Type counterType = target.GetType("Arc.Tests.Target.Counter", true);
            object counter = Activator.CreateInstance(counterType);
            counterType.GetMethod("Increment").Invoke(counter, null);
            Assert.Equal(11, (int)counterType.GetField("Value").GetValue(counter));

            Type meterType = extra.GetType("Arc.Tests.Extra.Meter", true);
            object meter = Activator.CreateInstance(meterType);
            Assert.Equal(11, (int)meterType.GetMethod("Read").Invoke(meter, new[] { counter }));
            Assert.Equal(new[] { "mixin saw 11", "read 11" }, (List<string>)meterType.GetField("Log").GetValue(meter));

            Type extraTwin = extra.GetType("Arc.Tests.Target.Twin", true);
            Assert.Equal("extra twin woven", extraTwin.GetMethod("Name").Invoke(Activator.CreateInstance(extraTwin), null));
            Type targetTwin = target.GetType("Arc.Tests.Target.Twin", true);
            Assert.Equal("target twin", targetTwin.GetMethod("Name").Invoke(Activator.CreateInstance(targetTwin), null));
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void AnAmbiguousOrMissingTargetIsReportedOnce()
    {
        WeaveSetResult result = WeaveWith("Arc.Tests.SplitErrors");
        Assert.False(result.Ok);
        Assert.Equal(2, result.Errors.Count);
        Assert.Single(result.Errors, e => e.Contains("target type Arc.Tests.Target.Twin is in more than one game assembly")
                                          && e.Contains("\"Arc.Tests.Target.Twin, Arc.Tests.Target\""));
        Assert.Single(result.Errors, e => e.Contains("target type Arc.Tests.Target.Nowhere does not exist"));
    }

    [Fact]
    public void MixinsForAnAbsentAssemblyAreLeftOut()
    {
        LoadPlan plan = new LoadPlan();
        plan.Mods.Add(new ModEntry { Manifest = new Manifest { Id = "split" }, Assembly = Fixture("Arc.Tests.SplitMod") });
        WeaveSetResult result = Pipeline.WeaveSet(new[] { "Arc.Tests.Target" }, new[] { Fixture("Arc.Tests.Target") }, plan, new[] { "Arc.Tests.Extra" });
        Assert.True(result.Ok, string.Join("\n", result.Errors));
        Assert.Single(result.Injections);
        Assert.Single(result.Assemblies[0].ChangedMethods);
    }

    [Fact]
    public void AnUnchangedAssemblyIsMarkedUnchanged()
    {
        LoadPlan plan = new LoadPlan();
        plan.Mods.Add(new ModEntry { Manifest = new Manifest { Id = "tests" }, Assembly = Fixture("Arc.Tests.Mod") });
        byte[][] games = { Fixture("Arc.Tests.Target"), Fixture("Arc.Tests.Extra") };
        WeaveSetResult result = Pipeline.WeaveSet(sGames, games, plan);
        Assert.True(result.Ok, string.Join("\n", result.Errors));
        Assert.True(result.Assemblies[0].Changed);
        Assert.False(result.Assemblies[1].Changed);
    }
}
