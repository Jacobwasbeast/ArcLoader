using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Gate))]
[WhenUsed("Arc.Tests.Mod.Hub::Ignored")]
public static class GateIgnoredMixin
{
    [Inject("Other", At.Return)]
    public static void Other(Gate self, ref CallbackInfo ci, ref int result)
    {
        result += 100;
    }
}
