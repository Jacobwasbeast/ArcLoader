using System;
using System.Collections.Generic;

namespace Arc.Tests;

[Collection("woven")]
public sealed class ModifyTests
{
    private readonly WovenFixture mW;
    private readonly object mShop;

    public ModifyTests(WovenFixture w)
    {
        mW = w;
        mW.Events.Clear();
        mShop = w.New("Workshop");
    }

    [Theory]
    [InlineData(5, false, 546)]
    [InlineData(5, true, 546)]
    [InlineData(2, true, 573)]
    public void ArgumentAndValueHandlersEachRunOnce(int size, bool large, int expected)
    {
        Assert.Equal(expected, mW.Call(mShop, "Order", size, large));
        Assert.Equal(1, mShop.GetType().GetField("Made").GetValue(mShop));
    }

    [Fact]
    public void ValuesComeFromCallsFieldsAndConstructors()
    {
        Assert.Equal(78 + 5 - 1 + 1 - 1, mW.Call(mShop, "Twice", 7));
        Assert.Equal(12, mW.Call(mShop, "Scaled", 4));
        Assert.Equal(9, mW.Call(mShop, "First", new List<int> { 4 }));
        Assert.Equal("box-5", mW.Call(mShop, "Label"));
    }

    [Fact]
    public void ConstantsMatchTheirType()
    {
        Assert.Equal(FormattableString.Invariant($"new {68} {11} {5000000004} {3f} {1.5}"), mW.Call(mShop, "Constants"));
    }

    [Fact]
    public void WrappedCallsChangeArgumentsOrSupplyTheResult()
    {
        Assert.Equal(10 + 4000 + 12 + 0, mW.Call(mShop, "Loop", 4));
        Assert.Equal(2, mShop.GetType().GetField("Made").GetValue(mShop));
        Assert.Equal(new[] { "combine 10", "before", "value 10", "value 4000", "combine 12", "before", "value 12", "value 0" },
            mW.Events.ToArray());
    }

    [Fact]
    public void WrappedCallsWorkInsideTry()
    {
        List<string> log = new List<string>();
        mW.Call(mShop, "Fill", log);
        Assert.Equal(new[] { "startTrue3", "wrapped work", "end" }, log.ToArray());
        log = new List<string> { "skip" };
        mW.Call(mShop, "Fill", log);
        Assert.Equal(new[] { "skip", "startTrue3", "end" }, log.ToArray());
    }

    [Theory]
    [InlineData("12", true, 12)]
    [InlineData("one", true, 1)]
    [InlineData("two", false, 0)]
    public void WrappedCallsPassReferencesThrough(string text, bool expected, int made)
    {
        Assert.Equal(expected, mW.Call(mShop, "Parse", text));
        Assert.Equal(made, mShop.GetType().GetField("Made").GetValue(mShop));
    }

    [Fact]
    public void StructReceiversAreWrappedByReference()
    {
        object counter = Activator.CreateInstance(mW.Target.GetType("Arc.Tests.Target.Counter", true));
        Assert.Equal(151, mW.Call(mShop, "Count", counter));
        counter.GetType().GetField("Value").SetValue(counter, 60);
        Assert.Equal(110, mW.Call(mShop, "Count", counter));
    }

    [Fact]
    public void HandlersReadAndChangeLocals()
    {
        Assert.Equal(1213 + "items0112".Length, mW.Call(mShop, "Tally", new List<int> { 1, 2 }));
    }

    [Fact]
    public void FieldWritesAreModifiedAndWrapped()
    {
        Assert.Equal(11, mW.Call(mShop, "Store", 5));
        Assert.Equal(11, mW.Call(mShop, "Store", 80));
    }

    [Fact]
    public void HooksStayBetweenTheCallsTheyName()
    {
        Assert.Equal(5 + 50 + 400, mW.Call(mShop, "Stages", 4));
    }

    [Fact]
    public void HooksCanChangeAnArgumentByReference()
    {
        Assert.Equal(15, mW.Call(mShop, "Clamp", 40, 5));
        Assert.Equal(12, mW.Call(mShop, "Clamp", 12, 5));
    }
}
