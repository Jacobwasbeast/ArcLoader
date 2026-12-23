using Arc.Tests.Target;

namespace Arc.Tests.BadRedirect;

[Mixin(typeof(Calculator))]
public static class BadRedirectMixin
{
    [Inject("Run", At.Invoke, Target = "Helper::Note", MinMatches = 2)]
    public static void TooFew(Calculator self, System.Collections.Generic.List<string> log, ref CallbackInfo ci)
    {
        log.Add("note");
    }

    [Redirect("Expression", "Helper::Value", MaxMatches = 0, MinMatches = 0)]
    public static int TooMany()
    {
        return 7;
    }

    [Redirect("Absolute", "System.Math::Abs(int)")]
    public static int AbsoluteRedirect(long x)
    {
        return (int)x;
    }
}
