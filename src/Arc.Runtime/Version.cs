namespace Arc;

public sealed class Version
{
    public Version(string text)
    {
        FriendlyString = text ?? "";
    }

    public string FriendlyString { get; }

    public override string ToString()
    {
        return FriendlyString;
    }
}
