namespace Arc.Loader;

public sealed class LoadException : System.Exception
{
    public LoadException(string message) : base(message)
    {
    }
}
