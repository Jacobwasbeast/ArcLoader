using Arc.Tests.Target;

namespace Arc.Tests.BadRedirect;

[Mixin(typeof(Calculator))]
public static class BadRedirectMixin
{
    [Redirect("Absolute", "System.Math::Abs(int)")]
    public static int AbsoluteRedirect(long x)
    {
        return (int)x;
    }
}
