namespace Arc;

public sealed class Version
{
    private readonly string mText;

    public Version(string text)
    {
        mText = text ?? "";
    }

    public string getFriendlyString()
    {
        return mText;
    }

    public override string ToString()
    {
        return mText;
    }
}
