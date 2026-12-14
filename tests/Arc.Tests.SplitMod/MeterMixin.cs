using Arc.Tests.Extra;
using Arc.Tests.Target;

namespace Arc.Tests.SplitMod;

[Mixin(typeof(Meter))]
public static class MeterMixin
{
    [Inject("Read", At.Head)]
    public static void Reading(Meter self, Counter counter, ref CallbackInfo ci, ref int result)
    {
        self.Log.Add("mixin saw " + counter.Value);
    }
}