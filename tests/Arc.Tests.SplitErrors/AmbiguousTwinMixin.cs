namespace Arc.Tests.SplitErrors;

[Mixin("Arc.Tests.Target.Twin")]
public static class AmbiguousTwinMixin
{
    [Inject("Name", At.Return)]
    public static void Named(object self, ref CallbackInfo ci, ref string result)
    {
        result += " ambiguous";
    }
}