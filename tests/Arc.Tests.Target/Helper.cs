using System.Collections.Generic;

namespace Arc.Tests.Target;

public static class Helper
{
    public static int ValueCalls;

    public static void Note(List<string> log, string text)
    {
        log.Add(text);
    }

    public static int Value()
    {
        ++ValueCalls;
        return 5;
    }
}
