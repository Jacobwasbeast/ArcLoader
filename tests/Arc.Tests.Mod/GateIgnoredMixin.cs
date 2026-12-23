using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Gate))]
[WhenUsed(typeof(Hub), nameof(Hub.Ignored))]
public static class GateIgnoredMixin
{
    [InjectionGroup("classification", MaxMatches = 1)]
    [Inject("Other", At.Return)]
    public static void Other(Gate self, ref CallbackInfo ci, ref int result)
    {
        result += 100;
    }
}
