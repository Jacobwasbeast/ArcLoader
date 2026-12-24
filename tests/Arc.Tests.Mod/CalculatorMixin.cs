using System.Collections.Generic;
using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Calculator))]
public static class CalculatorMixin
{
    [Inject("Add", At.Head)]
    public static void AddHead(Calculator self, int a, int b, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("add-head " + a + " " + b);
        if (a == 99)
        {
            result = -99;
            ci.Cancel();
        }
    }

    [Inject("Add", At.Return)]
    public static void AddReturn(Calculator self, ref CallbackInfo ci, ref int result)
    {
        result *= 10;
    }

    [Inject("Classify", At.Return)]
    public static void ClassifyReturn(Calculator self, int x, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("classify-return " + result);
    }

    [Inject("Classify", At.Return, Ordinal = 1, MinMatches = 3, MaxMatches = 3)]
    [Inject("Classify(long)", At.Return)]
    [Inject("LegacyClassify", At.Return)]
    [InjectionGroup("classification", MaxMatches = 1)]
    public static void ClassifyMiddle(Calculator self, int x, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("middle return " + result);
    }

    [Inject("Classify", At.Tail, Ordinal = 0)]
    public static void ClassifyTail(Calculator self, int x, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("classify-tail " + result);
    }

    [Inject("Sum", At.Head)]
    public static void SumHead(Calculator self, int n, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("sum-head " + n);
    }

    [Inject("Guarded", At.Invoke, Target = "Helper::Note")]
    public static void GuardedInvoke(Calculator self, List<string> log, ref CallbackInfo ci, ref int result)
    {
        log.Add("before-note");
        if (log.Contains("cancel"))
        {
            result = 5;
            ci.Cancel();
        }
    }

    [Inject("Guarded", At.Return)]
    public static void GuardedReturn(Calculator self, List<string> log, ref CallbackInfo ci, ref int result)
    {
        result += 1000;
    }

    [Inject("Run", At.Invoke, Target = "Helper::Absent", MinMatches = 0)]
    public static void OptionalCall(Calculator self, List<string> log, ref CallbackInfo ci)
    {
        log.Add("unexpected optional hook");
    }

    [Inject("Run", At.Invoke, Target = "Helper::Note", MaxMatches = 1)]
    public static void RunInvoke(Calculator self, List<string> log, ref CallbackInfo ci)
    {
        log.Add("before-two");
        if (log.Count > 0 && log[0] == "cancel")
            ci.Cancel();
    }

    [Inject("Run", At.Invoke, Target = "Helper::Note", After = true)]
    public static void RunAfter(Calculator self, List<string> log, ref CallbackInfo ci)
    {
        log.Add("after-two");
    }

    [Inject("Expression", At.Invoke, Target = "Helper::Value")]
    public static void ExpressionInvoke(Calculator self, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("expression");
        if (Record.Events.Contains("cancel-expression"))
        {
            result = 7;
            ci.Cancel();
        }
    }

    [Inject("Absolute", At.Invoke, Target = "System.Math::Abs(int)")]
    public static void ObserveBefore(Calculator self, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("before");
    }

    [Inject("Absolute", At.Invoke, Target = "System.Math::Abs(int)", After = true)]
    public static void ObserveAfter(Calculator self, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("after");
    }

    [Inject("Absolute", At.Tail)]
    public static void ObserveResult(Calculator self, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("result " + result);
    }

    [Redirect("Absolute", "System.Math::Abs(int)", MinMatches = 0)]
    public static int AbsoluteRedirect(int x)
    {
        Record.Events.Add("redirect");
        return x * 2;
    }

    [Redirect("Describe", "System.Object::ToString")]
    public static string DescribeRedirect(object o)
    {
        return "redirected " + o;
    }

    [Inject("Name", At.Invoke, Target = "System.Object::ToString")]
    public static void NameInvoke(Calculator self, ref CallbackInfo ci, ref string result)
    {
        Record.Events.Add("name");
    }

    [Overwrite("Secret")]
    public static int SecretOverwrite(Calculator self)
    {
        return 42;
    }

    [Inject("Shout", At.Return)]
    public static void ShoutReturn(string s, ref CallbackInfo ci, ref string result)
    {
        result = result + "!";
    }

    [Inject("Thrower", At.Head)]
    public static void ThrowerHead(Calculator self, int x, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("thrower " + x);
    }
}
