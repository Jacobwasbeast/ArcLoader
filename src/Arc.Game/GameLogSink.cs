using System.Collections.Generic;
using ConsolesForever.Platform;

namespace Arc.Game;

internal sealed class GameLogSink : ILogSink
{
    private readonly Dictionary<string, Logger> _loggers = new Dictionary<string, Logger>();

    public void Write(string level, string source, string message)
    {
        Find(source).WriteText(Level(level), message);
    }

    private static LogLevel Level(string level)
    {
        return level switch
        {
            "warn" => LogLevel.Warn,
            "error" => LogLevel.Error,
            _ => LogLevel.Info
        };
    }

    private Logger Find(string source)
    {
        lock (_loggers)
        {
            if (!_loggers.TryGetValue(source, out Logger logger))
            {
                logger = new Logger(source);
                _loggers.Add(source, logger);
            }

            return logger;
        }
    }
}
