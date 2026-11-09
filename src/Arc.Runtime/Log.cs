namespace Arc;

public static class Log
{
    public static void Info(string source, string message)
    {
        ModLoader.Write("info", source, message);
    }

    public static void Warn(string source, string message)
    {
        ModLoader.Write("warn", source, message);
    }

    public static void Error(string source, string message)
    {
        ModLoader.Write("error", source, message);
    }
}
