using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Calculator), Priority = 500)]
public static class EarlyMixin
{
    [Inject("Add", At.Head)]
    public static void AddFirst(Calculator self, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("add-first");
    }

    [Inject("Absolute", At.Invoke, Target = "System.Math::Abs(int)", After = true)]
    public static void ObserveFirst(Calculator self, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("early-after");
    }

    [Inject("Absolute", At.Return)]
    public static void FinishEarly(Calculator self, int x, ref CallbackInfo ci, ref int result)
    {
        if (x == -7)
        {
            result = 41;
            ci.Cancel();
        }
    }
}
