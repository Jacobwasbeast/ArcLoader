using ConsolesForever.Platform;

namespace Arc.Game;

internal sealed class GameLogSink : ILogSink
{
    private readonly Logger _logger = new Logger("arcloader");

    public void Write(string line)
    {
        _logger.WriteText(LogLevel.Info, line);
    }
}
