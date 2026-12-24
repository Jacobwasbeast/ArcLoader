using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Workshop))]
[WhenLoaded("partner", Absent = true)]
public static class AbsentModMixin
{
    [ModifyValue("Stages", "Workshop::Combine", Ordinal = 0, MinMatches = 3, MaxMatches = 3)]
    public static int FirstStage(int value)
    {
        return value + 50;
    }
}
