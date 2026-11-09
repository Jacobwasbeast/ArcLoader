using System.Collections.Generic;

namespace ArcSelfTest;

public static class Registry
{
    public const int Limit = 64;
    public static readonly List<string> Names;
    public static readonly string Start = "start";

    static Registry()
    {
        Names = new List<string> { "one", "two" };
    }
}
