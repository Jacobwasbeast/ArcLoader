namespace Arc.Tests.SplitMod;

[Mixin("Arc.Tests.Target.Twin, Arc.Tests.Extra")]
public static class ExtraTwinMixin
{
    [Inject("Name", At.Return)]
    public static void Named(object self, ref CallbackInfo ci, ref string result)
    {
        result += " woven";
    }
}