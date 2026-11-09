using System.Collections.Generic;

namespace Arc;

public sealed class ModContainer
{
    private readonly ModMetadata mMetadata;
    private readonly string mRootPath;
    internal readonly List<KeyValuePair<string, object>> Entrypoints = new List<KeyValuePair<string, object>>();

    internal ModContainer(ModMetadata metadata, string rootPath)
    {
        mMetadata = metadata;
        mRootPath = rootPath ?? "";
    }

    public ModMetadata getMetadata()
    {
        return mMetadata;
    }

    public string getRootPath()
    {
        return mRootPath;
    }
}
