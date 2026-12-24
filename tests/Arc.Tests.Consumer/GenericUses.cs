using Arc.Tests.Mod;

namespace Arc.Tests.Consumer;

public static class GenericUses
{
    public static int Closed()
    {
        return Shelf<string>.Kept;
    }

    public static int Open<T>()
    {
        return Shelf<T>.Kept;
    }
}
