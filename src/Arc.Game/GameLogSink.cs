using ConsolesForever.Platform;

namespace Arc.Game;

internal sealed class GameLogSink : ILogSink
{
    private readonly Logger mLogger = new Logger("arcloader");

    public void Write(string line)
    {
        mLogger.WriteText(LogLevel.Info, line);
    }
}
