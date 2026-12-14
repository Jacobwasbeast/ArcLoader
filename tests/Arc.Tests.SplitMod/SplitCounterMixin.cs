using Arc.Tests.Target;

namespace Arc.Tests.SplitMod;

[Mixin(typeof(Counter))]
public static class SplitCounterMixin
{
    [Inject("Increment", At.Tail)]
    public static void Bump(ref Counter self, ref CallbackInfo ci)
    {
        self.Value += 10;
    }
}