using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Gate))]
[WhenUsed(typeof(Hub))]
public static class GateWantedMixin
{
    [Inject("Value", At.Return)]
    public static void Value(Gate self, ref CallbackInfo ci, ref int result)
    {
        result += 100;
    }
}
