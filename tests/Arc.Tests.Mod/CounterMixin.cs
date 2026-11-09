using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Counter))]
public static class CounterMixin
{
    [Inject("Increment", At.Tail)]
    public static void Bump(ref Counter self, ref CallbackInfo ci)
    {
        self.Value += 100;
    }
}
