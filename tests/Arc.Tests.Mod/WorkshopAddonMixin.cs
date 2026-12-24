using System.Collections.Generic;
using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Workshop), Priority = 1100)]
public static class WorkshopAddonMixin
{
    [ModifyArgument("Order", "Workshop::Combine", 0)]
    public static int FirstArgument(int value)
    {
        return value * 2;
    }

    [ModifyValue("Order", "Workshop::Combine")]
    public static int Combined(int value)
    {
        return -value;
    }

    [WrapCall("Loop", "Workshop::Combine")]
    public static bool Seen(Workshop receiver, ref int a, ref int b, ref int c, ref int result)
    {
        Record.Events.Add("combine " + b + c);
        return true;
    }

    [Inject("Loop", At.Invoke, Target = "Workshop::Combine")]
    public static void BeforeCombine(Workshop self, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("before");
    }

    [ModifyValue("Loop", "Workshop::Combine")]
    public static int LoopValue(int value)
    {
        Record.Events.Add("value " + value);
        return value;
    }

    [Redirect("Fill", "System.Collections.Generic.List`1::Add", Ordinal = 0)]
    public static void Add(List<string> log, string text, Workshop self, List<string> argument)
    {
        log.Add(text + (log == argument) + self.Scale);
    }
}
