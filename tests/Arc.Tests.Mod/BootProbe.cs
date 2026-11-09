namespace Arc.Tests.Mod;

public sealed class BootProbe
{
    public static int Constructed;

    public BootProbe()
    {
        ++Constructed;
    }
}
