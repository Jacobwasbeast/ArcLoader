using Arc.Tests.Target;

namespace Arc.Tests.Mod;

public static class DisplayHelper
{
    public static int Read(int count)
    {
        return count;
    }

    public static int Read(string caption)
    {
        return new Calculator().Classify(caption.Length);
    }
}
