using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Arc.Tests.Target;

public static class Helper
{
    public static int ValueCalls;

    [DllImport("arc_test_counter", EntryPoint = "read_count")]
    public static extern int ReadCount();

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
