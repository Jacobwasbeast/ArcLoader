using System.Collections.Generic;
using System.Text;
using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Workshop))]
public static class WorkshopMixin
{
    [ModifyArgument("Order", "Workshop::Combine", 0)]
    public static int FirstArgument(int value)
    {
        return value + 1;
    }

    [ModifyArgument("Order", "Workshop::Combine", 2)]
    public static int LastArgument(int value, Workshop self, int size, bool large)
    {
        return large ? value - size : value;
    }

    [ModifyValue("Twice", "System.Math::Max(int,int)", Ordinal = 1, MinMatches = 2, MaxMatches = 2)]
    public static int SecondMax(int value)
    {
        return value + 5;
    }

    [ModifyValue("Scaled", "Workshop::Scale")]
    public static int ReadScale(int value, Workshop self)
    {
        return value + self.Made;
    }

    [ModifyValue("First", "System.Collections.Generic.List`1::get_Item")]
    public static int ReadItem(int value)
    {
        return value * 2;
    }

    [ModifyValue("Label", "System.Text.StringBuilder::.ctor")]
    public static StringBuilder Started(StringBuilder value)
    {
        return value.Append('-');
    }

    [ModifyConstant("Constants", 64)]
    public static int SmallConstant(int value)
    {
        return value + 1;
    }

    [ModifyConstant("Constants", 7L)]
    [ModifyConstant("Constants", 5000000000L)]
    public static long WideConstant(long value)
    {
        return value + 1;
    }

    [ModifyConstant("Constants", 0.5f)]
    public static float FloatConstant(float value)
    {
        return value * 2;
    }

    [ModifyConstant("Constants", 0.25)]
    public static double DoubleConstant(double value)
    {
        return value * 2;
    }

    [ModifyConstant("Constants", "tag ")]
    public static string TextConstant(string value)
    {
        return "new ";
    }

    [WrapCall("Loop", "Workshop::Combine")]
    public static bool SkipOdd(Workshop receiver, ref int a, ref int b, ref int c, ref int result, Workshop self, int count)
    {
        if (c == 1)
        {
            result = 1000 * count;
            return false;
        }

        b = 1;
        return c != 3;
    }

    [WrapCall("Fill", "Helper::Note")]
    public static bool Note(ref List<string> log, ref string text)
    {
        text = "wrapped " + text;
        return !log.Contains("skip");
    }

    [WrapCall("Parse", "System.Int32::TryParse(string,int&)")]
    public static bool ParseWord(ref string text, ref int number, ref bool result)
    {
        if (text != "one")
            return true;
        number = 1;
        result = true;
        return false;
    }

    [WrapCall("Count", "Counter::Increment")]
    public static bool Increment(ref Counter counter)
    {
        counter.Value += 50;
        return counter.Value < 100;
    }

    [Inject("Tally", At.Invoke, Target = "Workshop::Combine")]
    public static void SeeTotal(Workshop self, List<int> items, ref CallbackInfo ci, ref int result,
        [Local] ref int total, [Local(Ordinal = 1)] int index, [Local] ref string label)
    {
        total += 100;
        label += index;
    }

    [ModifyValue("Tally", "Workshop::Combine")]
    public static int AddTotal(int value, [Local] int total)
    {
        return value + (total > 200 ? 1000 : 0);
    }

    [WrapCall("Tally", "System.Collections.Generic.List`1::get_Count")]
    public static bool Shorten(List<int> receiver, ref int result, [Local] int total)
    {
        result = 1;
        return total < 300;
    }

    [ModifyArgument("Store", "Workshop::Made", 0)]
    public static int StoreMore(int amount)
    {
        return amount + 1;
    }

    [WrapCall("Store", "Workshop::Made")]
    public static bool KeepLarge(Workshop receiver, ref int amount)
    {
        amount *= 2;
        return amount < 100;
    }

    [ModifyValue("Stages", "Workshop::Combine", From = "System.Math::Abs(int)", To = "Helper::Value", ExpectedMatches = 1)]
    public static int SecondStage(int value)
    {
        return value + 1;
    }

    [Inject("Clamp", At.Head)]
    public static void RaiseLimit(Workshop self, int value, ref int limit, ref CallbackInfo ci, ref int result)
    {
        limit += 10;
    }
}
