namespace Arc;

internal interface ILogSink
{
    void Write(string level, string source, string message);
}
