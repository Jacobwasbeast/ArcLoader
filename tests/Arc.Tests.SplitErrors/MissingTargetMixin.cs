namespace Arc.Tests.SplitErrors;

[Mixin("Arc.Tests.Target.Nowhere")]
public static class MissingTargetMixin
{
    [Inject("Run", At.Head)]
    public static void Running(ref CallbackInfo ci)
    {
    }
}