using System.Collections.Generic;
using Arc.Tests.Target;

namespace Arc.Tests.BadRedirect;

[Mixin(typeof(Workshop))]
public static class BadWorkshopMixin
{
    [ModifyArgument("Order", "Workshop::Combine", 3)]
    public static int MissingArgument(int value)
    {
        return value;
    }

    [ModifyValue("Scaled", "Workshop::Scale")]
    public static long WrongValue(long value)
    {
        return value;
    }

    [ModifyValue("Fill", "Helper::Note")]
    public static int NoValue(int value)
    {
        return value;
    }

    [ModifyValue("First", "System.Collections.Generic.List`1::get_Item")]
    public static int WrongContext(int value, int index)
    {
        return value;
    }

    [WrapCall("Loop", "Workshop::Combine")]
    public static bool MissingResult(Workshop receiver, ref int a, ref int b, ref int c)
    {
        return true;
    }

    [WrapCall("Count", "Counter::Increment")]
    public static bool CopiedStruct(Counter counter)
    {
        return true;
    }

    [ModifyValue("Tally", "Workshop::Combine")]
    public static int AbsentLocal(int value, [Local] double weight)
    {
        return value;
    }

    [ModifyValue("Tally", "Workshop::Combine")]
    public static int WrongIndex(int value, [Local(Index = 0)] string label)
    {
        return value;
    }

    [ModifyValue("Stages", "Workshop::Combine", From = "Helper::Note")]
    public static int NoBoundary(int value)
    {
        return value;
    }

    [Inject("Count", At.Invoke, Target = "Workshop::Increment")]
    public static void WrongOwner(Workshop self, Counter counter, ref CallbackInfo ci, ref int result)
    {
    }

    [ModifyConstant("Constants", 65)]
    public static int AbsentConstant(int value)
    {
        return value;
    }
}
