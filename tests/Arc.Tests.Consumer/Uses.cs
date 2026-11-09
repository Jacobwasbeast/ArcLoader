using Arc.Tests.Mod;

namespace Arc.Tests.Consumer;

public static class Uses
{
    public static int Touch()
    {
        return Hub.Wanted;
    }
}
