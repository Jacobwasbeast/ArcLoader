using System;
using System.Collections.Generic;
using System.IO;
using Arc.Loader;
using Arc.Metadata;
using Arc.Mixin;

namespace Arc.Tests;

public sealed class WeaveErrorTests
{
    private static Image Load(string name)
    {
        return Image.Read(name, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".dll")));
    }

    [Theory]
    [InlineData("first", "second")]
    [InlineData("second", "first")]
    public void OptionalRedirectsCannotClaimTheSameCall(string first, string second)
    {
        var weaver = new Weaver(Load("Arc.Tests.Target"));
        weaver.AddMod(first, Load("Arc.Tests.Mod"));
        weaver.AddMod(second, Load("Arc.Tests.Mod"));
        weaver.ClaimOnly(hook => hook.Method == "Absolute" && hook.Kind == InjectionKind.Redirect);
        string failure = Assert.Single(weaver.Weave().Errors);
        Assert.Contains("first:", failure);
        Assert.Contains("second:", failure);
        Assert.Contains("System.Math::Abs(int)", failure);
    }

    [Fact]
    public void TheWovenImageRoundTripsThroughTheReader()
    {
        Weaver weaver = new Weaver(Load("Arc.Tests.Target"));
        weaver.AddMod("tests", Load("Arc.Tests.Mod"));
        WeaveResult result = weaver.Weave();
        Assert.True(result.Ok, string.Join("\n", result.Errors));
        Image again = Image.Read("again", result.Image);
        Arc.Metadata.Module m = new Arc.Metadata.Module(again);
        Assert.NotNull(m.FindType("Arc.Tests.Target.Calculator"));
        Assert.Equal(31, result.ChangedMethods.Count);
    }

    [Fact]
    public void DriftingSelectorsReportTheModAndBothBounds()
    {
        Weaver weaver = new Weaver(Load("Arc.Tests.Target"));
        weaver.AddMod("example", Load("Arc.Tests.BadRedirect"));
        WeaveResult result = weaver.Weave();
        Assert.False(result.Ok);
        Assert.Contains(result.Errors, e => e.Contains("example:") && e.Contains("Helper::Note matched 1, minimum is 2"));
        Assert.Contains(result.Errors, e => e.Contains("example:") && e.Contains("Helper::Value matched 1, maximum is 0"));
    }

    [Fact]
    public void RedirectHandlerParameterTypesMustMatchTheCall()
    {
        Weaver weaver = new Weaver(Load("Arc.Tests.Target"));
        weaver.AddMod("bad", Load("Arc.Tests.BadRedirect"));
        WeaveResult result = weaver.Weave();
        Assert.False(result.Ok);
        Assert.Contains(result.Errors, e => e.Contains("parameter 1 is long, the call passes int"));
    }

    [Theory]
    [InlineData("MissingArgument", "Workshop::Combine takes 3 arguments, argument 3 is out of range")]
    [InlineData("WrongValue", "value handler parameter 1 is long, the call passes int")]
    [InlineData("NoValue", "Helper::Note returns no value")]
    [InlineData("WrongContext", "handler signature does not fit")]
    [InlineData("MissingResult", "wrap handler takes 4 parameters, the call passes 5")]
    [InlineData("CopiedStruct", "pass a struct receiver by ref")]
    [InlineData("AbsentLocal", "there is no double local with ordinal 0; the method has 0 int, 1 string")]
    [InlineData("WrongIndex", "local 0 is not a string; the method has 0 int, 1 string")]
    [InlineData("NoBoundary", "no call to Helper::Note to search from or to")]
    [InlineData("WrongOwner", "matched 0, minimum is 1; the method uses Arc.Tests.Target.Counter::Increment")]
    [InlineData("AbsentConstant", "constant 65 matched 0, minimum is 1")]
    public void ModifiersThatDoNotFitNameTheHandlerAndReason(string handler, string reason)
    {
        var weaver = new Weaver(Load("Arc.Tests.Target"));
        weaver.AddMod("example", Load("Arc.Tests.BadRedirect"));
        weaver.ClaimOnly(hook => hook.Where.Contains("::" + handler + "("));
        string error = Assert.Single(weaver.Weave().Errors, e => !e.Contains("BrokenAccess"));
        Assert.Contains("example:", error);
        Assert.Contains(handler, error);
        Assert.Contains(reason, error);
    }

    [Fact]
    public void BrokenAccessorsIdentifyTheirModAndTarget()
    {
        Weaver weaver = new Weaver(Load("Arc.Tests.Target"));
        weaver.AddMod("broken-widget", Load("Arc.Tests.BadRedirect"));
        WeaveResult result = weaver.Weave();

        Assert.False(result.Ok);
        Assert.Contains(result.Errors, e => e.Contains("broken-widget:") && e.Contains("Create") && e.Contains("ref"));
        Assert.Contains(result.Errors, e => e.Contains("broken-widget:") && e.Contains("Widget::_oldName"));
        Assert.Contains(result.Errors, e => e.Contains("broken-widget:") && e.Contains("Widget::Record") && e.Contains("int"));
    }

    [Theory]
    [InlineData("missing", "selected 0, minimum is 1")]
    [InlineData("duplicate", "selected 2, maximum is 1")]
    public void GroupsCountSelectedSitesAcrossHandlers(string name, string reason)
    {
        var weaver = new Weaver(Load("Arc.Tests.Target"));
        weaver.AddMod("alternatives", Load("Arc.Tests.SplitErrors"));
        weaver.ClaimOnly(hook => hook.GroupName == name);
        WeaveResult result = weaver.Weave();

        string error = Assert.Single(result.Errors);
        Assert.Contains("alternatives:", error);
        Assert.Contains("injection group " + name, error);
        Assert.Contains(reason, error);
        Assert.Contains(name == "missing" ? "method entry" : "return ordinal 1", error);
        Assert.Null(result.Image);
    }

    [Fact]
    public void ManifestErrorsAreReported()
    {
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"Bad Id\",\"version\":\"1.0.0\"}", "x"));
        Assert.Throws<LoadException>(() => Manifest.Parse("{\"id\":\"ok\",\"version\":\"one\"}", "x"));
        Manifest m = Manifest.Parse("{\"id\":\"ok\",\"version\":\"1.2.3\",\"depends\":{\"arc\":\">=0.1.0 <1.0.0\"}}", "x");
        Assert.Single(m.Depends);
        Assert.True(new Version("0.5.0").Satisfies(m.Depends[0].Range));
        Assert.False(new Version("1.0.0").Satisfies(m.Depends[0].Range));
    }

    [Fact]
    public void PlannerOrdersByDependencyAndRejectsCycles()
    {
        ModEntry a = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"a\",\"version\":\"1.0.0\",\"depends\":{\"b\":\"*\"}}", "a"), Folder = "a" };
        ModEntry b = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"b\",\"version\":\"1.0.0\"}", "b"), Folder = "b" };
        LoadPlan plan = Planner.Plan(new List<ModEntry>(), new List<ModEntry> { a, b }, "pc", new List<string>());
        Assert.True(plan.Ok);
        Assert.Equal("b", plan.Mods[0].Manifest.Id);
        ModEntry c = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"c\",\"version\":\"1.0.0\",\"depends\":{\"d\":\"*\"}}", "c"), Folder = "c" };
        ModEntry d = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"d\",\"version\":\"1.0.0\",\"depends\":{\"c\":\"*\"}}", "d"), Folder = "d" };
        LoadPlan cyclic = Planner.Plan(new List<ModEntry>(), new List<ModEntry> { c, d }, "pc", new List<string>());
        Assert.Contains(cyclic.Errors, e => e.Contains("cycle"));
        ModEntry e1 = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"e\",\"version\":\"1.0.0\",\"depends\":{\"f\":\">=2.0.0\"}}", "e"), Folder = "e" };
        ModEntry f1 = new ModEntry { Manifest = Manifest.Parse("{\"id\":\"f\",\"version\":\"1.0.0\"}", "f"), Folder = "f" };
        LoadPlan old = Planner.Plan(new List<ModEntry>(), new List<ModEntry> { e1, f1 }, "pc", new List<string>());
        Assert.Contains(old.Errors, e => e.Contains("needs f >=2.0.0"));
    }
}
