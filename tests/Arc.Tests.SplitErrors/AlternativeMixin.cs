namespace Arc.Tests.SplitErrors;

[Mixin("Arc.Tests.Target.Calculator")]
public static class AlternativeMixin
{
    [InjectionGroup("missing")]
    [Inject("Previous", At.Head)]
    [Inject("Other", At.Head)]
    public static void Missing(object self, ref CallbackInfo ci)
    {
        ci.Cancel();
    }

    [InjectionGroup("duplicate", MaxMatches = 1)]
    [Inject("Classify", At.Return, Ordinal = 1)]
    public static void Classify(object self, int value, ref CallbackInfo ci, ref int result)
    {
        result += value;
    }

    [Redirect("Absolute", "System.Math::Abs(int)")]
    [InjectionGroup("duplicate")]
    public static int Absolute(int value)
    {
        return value;
    }
}
