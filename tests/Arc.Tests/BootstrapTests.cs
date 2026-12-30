using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Arc.Metadata;
using Arc.Mixin;

namespace Arc.Tests;

public sealed class BootstrapTests
{
    private static byte[] Fixture(string name)
    {
        return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".dll"));
    }

    [Fact]
    public void BootstrapRegistersModsWithoutBuildingEntrypoints()
    {
        Weaver weaver = new Weaver(Image.Read("Arc.Tests.Target", Fixture("Arc.Tests.Target")));
        byte[] mod = Fixture("Arc.Tests.Mod");
        Image modImage = Image.Read("Arc.Tests.Mod", mod);
        weaver.AddMod("tests", modImage);
        BootEntry entry = new BootEntry { Id = "probe", Name = "Probe", Version = "1.0.0", Description = "", Folder = "/mods/probe", Authors = "", Icon = "assets/probe/icon.png", Depends = "arc-api\t>=0.1.0\t!", Contributors = "Alex", Parent = "host", License = "MIT", Contact = "issues\thttps://example.test", Custom = "{\"probe\":1}", Assembly = modImage, OlderGameVersion = "1.16" };
        entry.Provides.Add("storage");
        entry.Entrypoints.Add(new KeyValuePair<string, string>("custom", "Arc.Tests.Mod.BootProbe"));
        weaver.Bootstrap(new List<BootEntry> { entry }, "game", "config", "wiiu");
        WeaveResult result = weaver.Weave();
        Assert.True(result.Ok, string.Join("\n", result.Errors));

        AssemblyLoadContext context = new AssemblyLoadContext("arc-bootstrap", true);
        Assembly target = context.LoadFromStream(new MemoryStream(result.Image));
        Assembly loadedMod = null;
        context.Resolving += (c, name) =>
        {
            if (name.Name == "Arc.Tests.Target")
                return target;
            if (name.Name == "Arc.Tests.Mod")
                return loadedMod ??= c.LoadFromStream(new MemoryStream(mod));
            return null;
        };
        Type loader = target.GetType("Arc.ModLoader", true);
        List<string> calls = (List<string>)loader.GetField("Calls").GetValue(null);

        loader.GetMethod("Bootstrap").Invoke(null, null);
        Assert.Equal(new[] { "paths game config", "platform wiiu", "register probe /mods/probe assets/probe/icon.png arc-api >=0.1.0 !", "details probe Alex host MIT issues https://example.test {\"probe\":1}", "older probe 1.16", "provide probe storage" }, calls);
        Assert.Null(loadedMod);

        loader.GetMethod("BootstrapEntrypoints").Invoke(null, null);
        Assert.Equal("entrypoint probe custom BootProbe", calls[calls.Count - 1]);
        Assert.Equal(1, (int)loadedMod.GetType("Arc.Tests.Mod.BootProbe", true).GetField("Constructed").GetValue(null));
        context.Unload();
    }
}
