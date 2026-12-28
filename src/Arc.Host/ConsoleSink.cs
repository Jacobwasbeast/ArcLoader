using System;

namespace Arc.Host;

internal sealed class ConsoleSink : ILogSink
{
    public void Write(string level, string source, string message)
    {
        Console.WriteLine("[" + level + "] [" + source + "] " + message);
    }
}
