using System;
using System.Collections.Generic;
using System.IO;
using Arc.Loader;

namespace Arc.Host.Tests;

public sealed class HookComparisonTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("arc-hook-reports-");

    private static byte[] Fixture(string name)
    {
        return File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".dll"));
    }

    private string Check(string file, bool consumer, bool server = false)
    {
        string path = Path.Combine(_root.FullName, file);
        var plan = new LoadPlan();
        plan.Mods.Add(new ModEntry { Manifest = new Manifest { Id = "hooks" }, Assembly = Fixture("Arc.Tests.Mod") });
        if (consumer)
            plan.Mods.Add(new ModEntry { Manifest = new Manifest { Id = "consumer" }, Assembly = Fixture("Arc.Tests.Consumer") });

        var diagnostics = new LaunchDiagnostics(path);
        diagnostics.ReportPlan(plan, plan.Mods, "fixture");
        var result = Pipeline.WeaveSet(new[] { "Arc.Tests.Target" }, new[] { Fixture("Arc.Tests.Target") }, plan,
            Array.Empty<string>(), null, diagnostics.RecordHooks);
        Assert.True(result.Ok, string.Join("\n", result.Errors));
        Assert.Equal(0, diagnostics.Finish(0, server));
        return path;
    }

    [Fact]
    public void ActivatingAHookChangesTheComparison()
    {
        string before = Check("before.json", false);
        string same = Check("same.json", false);
        string after = Check("after.json", true);
        Assert.Equal(0, HookComparison.Run(before, same));
        Assert.Equal(4, HookComparison.Run(before, after));
    }

    [Fact]
    public void ComparingDifferentSidesOrIncompleteReportsFails()
    {
        string client = Check("client.json", false);
        string server = Check("server.json", false, true);
        string legacy = Path.Combine(_root.FullName, "legacy.json");
        File.WriteAllText(legacy, """{"schemaVersion":1,"side":"client","gameBuild":"fixture","exitCode":0}""");
        Assert.Equal(2, HookComparison.Run(client, server));
        Assert.Equal(2, HookComparison.Run(client, legacy));
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
