using System;
using System.Collections.Generic;

namespace Arc.Tests;

[Collection("woven")]
public sealed class WeaverTests
{
    private readonly WovenFixture mW;

    public WeaverTests(WovenFixture w)
    {
        mW = w;
        mW.Events.Clear();
    }

    [Fact]
    public void HeadAndReturnInjectionsRunInPriorityOrder()
    {
        object calc = mW.New("Calculator");
        Assert.Equal(50, mW.Call(calc, "Add", 2, 3));
        Assert.Equal(new[] { "add-first", "add-head 2 3" }, mW.Events.ToArray());
    }

    [Fact]
    public void HeadCancelReturnsTheHandlerResult()
    {
        object calc = mW.New("Calculator");
        Assert.Equal(-99, mW.Call(calc, "Add", 99, 1));
        Assert.Equal(0, (int)calc.GetType().GetField("Calls").GetValue(calc));
    }

    [Fact]
    public void ReturnOrdinalSelectsOnlyTheMiddleBranch()
    {
        object calc = mW.New("Calculator");
        mW.Call(calc, "Classify", -4);
        mW.Call(calc, "Classify", 0);
        mW.Call(calc, "Classify", 4);
        Assert.Equal(new[] { "classify-return -1", "classify-return 0", "middle return 0", "classify-return 1", "classify-tail 1" },
            mW.Events.ToArray());
    }

    [Fact]
    public void ReturnRunsAtEveryReturnAndTailOnlyAtTheLast()
    {
        object calc = mW.New("Calculator");
        Assert.Equal(-1, mW.Call(calc, "Classify", -4));
        Assert.Equal(1, mW.Call(calc, "Classify", 4));
        Assert.Equal(new[] { "classify-return -1", "classify-return 1", "classify-tail 1" }, mW.Events.ToArray());
    }

    [Fact]
    public void HeadRunsOnceWhenALoopBranchesToTheFirstInstruction()
    {
        object calc = mW.New("Calculator");
        Assert.Equal(6, mW.Call(calc, "Sum", 3));
        Assert.Equal(new[] { "sum-head 3" }, mW.Events.ToArray());
    }

    [Fact]
    public void InvokeInsideTryRunsAndReturnSeesTheResult()
    {
        object calc = mW.New("Calculator");
        List<string> log = new List<string>();
        Assert.Equal(1004, mW.Call(calc, "Guarded", log));
        Assert.Equal(new[] { "try", "before-note", "inside", "finally" }, log.ToArray());
    }

    [Fact]
    public void CancelInsideTryLeavesThroughFinally()
    {
        object calc = mW.New("Calculator");
        List<string> log = new List<string> { "cancel" };
        Assert.Equal(5, mW.Call(calc, "Guarded", log));
        Assert.Equal(new[] { "cancel", "try", "before-note", "finally" }, log.ToArray());
    }

    [Fact]
    public void InvokeBeforeAndAfterACall()
    {
        object calc = mW.New("Calculator");
        List<string> log = new List<string>();
        mW.Call(calc, "Run", log);
        Assert.Equal(new[] { "one", "before-two", "two", "after-two", "three" }, log.ToArray());
    }

    [Fact]
    public void InvokeCancelReturnsBeforeTheCall()
    {
        object calc = mW.New("Calculator");
        List<string> log = new List<string> { "cancel" };
        mW.Call(calc, "Run", log);
        Assert.Equal(new[] { "cancel", "one", "before-two" }, log.ToArray());
    }

    [Fact]
    public void InvokeInsideAnExpressionCanCancel()
    {
        object calc = mW.New("Calculator");
        Assert.Equal(15, mW.Call(calc, "Expression"));
        mW.Events.Add("cancel-expression");
        Assert.Equal(7, mW.Call(calc, "Expression"));
    }

    [Fact]
    public void ObserveTheRedirectInPriorityOrder()
    {
        Assert.Equal(-10, mW.Call(mW.New("Calculator"), "Absolute", -5));
        Assert.Equal(new[] { "before", "redirect", "early-after", "after", "result -10" }, mW.Events.ToArray());
    }

    [Fact]
    public void ReturnCancellationBypassesLaterHandlers()
    {
        Assert.Equal(41, mW.Call(mW.New("Calculator"), "Absolute", -7));
        Assert.Equal(new[] { "before", "redirect", "early-after", "after" }, mW.Events.ToArray());
    }

    [Fact]
    public void RedirectReplacesStaticAndVirtualCalls()
    {
        object calc = mW.New("Calculator");
        Assert.Equal(-10, mW.Call(calc, "Absolute", -5));
        Assert.Equal("redirected 12", mW.Call(calc, "Describe", (object)12));
    }

    [Fact]
    public void InvokeBeforeAConstrainedCallKeepsItsPrefix()
    {
        Assert.Equal("Friday", mW.Call(mW.New("Calculator"), "Name", DayOfWeek.Friday));
        Assert.Equal(new[] { "name" }, mW.Events.ToArray());
    }

    [Fact]
    public void OverwriteReplacesTheBody()
    {
        object calc = mW.New("Calculator");
        Assert.Equal(42, mW.Call(calc, "Secret"));
    }

    [Fact]
    public void StaticTargetsWork()
    {
        Assert.Equal("HI!", mW.CallStatic("Calculator", "Shout", "hi"));
    }

    [Fact]
    public void ExceptionsStillPropagate()
    {
        object calc = mW.New("Calculator");
        Assert.Throws<InvalidOperationException>(() => mW.Call(calc, "Thrower", 9));
        Assert.Equal(new[] { "thrower 9" }, mW.Events.ToArray());
    }

    [Fact]
    public void StructSelfIsPassedByReference()
    {
        Type counter = mW.Target.GetType("Arc.Tests.Target.Counter", true);
        object boxed = Activator.CreateInstance(counter);
        counter.GetMethod("Increment").Invoke(boxed, null);
        Assert.Equal(101, (int)counter.GetField("Value").GetValue(boxed));
    }

    [Fact]
    public void ConstructorReturnSeesTheBuiltObject()
    {
        object widget = mW.New("Widget", "w");
        List<string> log = (List<string>)widget.GetType().GetField("Log").GetValue(widget);
        Assert.Equal(new[] { "ctor", "mixin saw w" }, log.ToArray());
    }

    [Fact]
    public void ReturnAfterAFinallyRunsOutsideTheHandler()
    {
        object widget = mW.New("Widget", "w");
        mW.Call(widget, "AddParts", new List<string> { "a", "b" });
        List<string> log = (List<string>)widget.GetType().GetField("Log").GetValue(widget);
        Assert.Equal(new[] { "ctor", "mixin saw w", "a", "b", "parts added 2" }, log.ToArray());
    }

    [Fact]
    public void OverloadsAreChosenBySelectorOrHandler()
    {
        object o = mW.New("Overloads");
        Assert.Equal("int#", mW.Call(o, "Pick", 1));
        Assert.Equal("string+", mW.Call(o, "Pick", "x"));
    }
}
