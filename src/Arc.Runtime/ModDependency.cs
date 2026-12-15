namespace Arc;

public sealed class ModDependency
{
    private readonly string mModId;
    private readonly string mVersionRange;
    private readonly bool mOptional;

    internal ModDependency(string modId, string versionRange, bool optional)
    {
        mModId = modId;
        mVersionRange = versionRange;
        mOptional = optional;
    }

    public string getModId()
    {
        return mModId;
    }

    public string getVersionRange()
    {
        return mVersionRange;
    }

    public bool isOptional()
    {
        return mOptional;
    }
}
