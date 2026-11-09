using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Arc.Metadata;
using Arc.Mixin;

namespace Arc.Tests;

public sealed class WhenUsedTests
{
    private static byte[] Fixture(string name)
    {
        return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".dll"));
    }

    private static (WeaveResult result, int value, int other) WeaveGate(bool withConsumer)
    {
        Weaver weaver = new Weaver(Image.Read("Arc.Tests.Target", Fixture("Arc.Tests.Target")));
        byte[] mod = Fixture("Arc.Tests.Mod");
        weaver.AddMod("tests", Image.Read("Arc.Tests.Mod", mod));
        if (withConsumer)
            weaver.AddMod("consumer", Image.Read("Arc.Tests.Consumer", Fixture("Arc.Tests.Consumer")));
        WeaveResult result = weaver.Weave();
        Assert.True(result.Ok, string.Join("\n", result.Errors));
        AssemblyLoadContext context = new AssemblyLoadContext("arc-when-used-" + withConsumer, true);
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
        object gate = Activator.CreateInstance(target.GetType("Arc.Tests.Target.Gate", true));
        int value = (int)gate.GetType().GetMethod("Value").Invoke(gate, null);
        int other = (int)gate.GetType().GetMethod("Other").Invoke(gate, null);
        context.Unload();
        return (result, value, other);
    }

    [Fact]
    public void GatedMixinsStayOutUntilAnotherModUsesTheirMember()
    {
        (WeaveResult alone, int aloneValue, int aloneOther) = WeaveGate(false);
        Assert.Equal(1, aloneValue);
        Assert.Equal(2, aloneOther);
        Assert.Contains(alone.Unused, i => i.TargetType == "Arc.Tests.Target.Gate" && i.Method == "Value");
        Assert.Contains(alone.Unused, i => i.TargetType == "Arc.Tests.Target.Gate" && i.Method == "Other");

        (WeaveResult used, int usedValue, int usedOther) = WeaveGate(true);
        Assert.Equal(101, usedValue);
        Assert.Equal(2, usedOther);
        Assert.DoesNotContain(used.Unused, i => i.Method == "Value");
        Assert.Contains(used.Unused, i => i.Method == "Other");
    }

    [Fact]
    public void ModuleFindsMemberReferences()
    {
        Arc.Metadata.Module consumer = new Arc.Metadata.Module(Image.Read("Arc.Tests.Consumer", Fixture("Arc.Tests.Consumer")));
        Assert.True(consumer.ReferencesMember("Arc.Tests.Mod.Hub", "Wanted"));
        Assert.False(consumer.ReferencesMember("Arc.Tests.Mod.Hub", "Ignored"));
        Assert.False(consumer.ReferencesMember("Arc.Tests.Mod.Other", "Wanted"));
    }
}
