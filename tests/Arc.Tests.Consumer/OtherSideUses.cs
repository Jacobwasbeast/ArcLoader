using Arc.Tests.Mod;
using Arc.Tests.Target;

namespace Arc.Tests.Consumer;

public static class OtherSideUses
{
    public static int Direct()
    {
        return Shelf<Calculator>.Kept;
    }

    public static int Derived()
    {
        return Shelf<Gadget>.Kept;
    }
}
