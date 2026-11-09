using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Overloads))]
public static class OverloadMixin
{
    [Inject("Pick(string)", At.Return)]
    public static void PickString(Overloads self, ref CallbackInfo ci, ref string result)
    {
        result = result + "+";
    }

    [Inject("Pick", At.Return)]
    public static void PickInt(Overloads self, int x, ref CallbackInfo ci, ref string result)
    {
        result = result + "#";
    }
}
