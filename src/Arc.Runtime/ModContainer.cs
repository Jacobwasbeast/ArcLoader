using System.Collections.Generic;

namespace Arc;

public sealed class ModContainer
{
    internal ModContainer(ModMetadata metadata, string rootPath)
    {
        Metadata = metadata;
        RootPath = rootPath ?? "";
    }

    public ModMetadata Metadata { get; }
    public string RootPath { get; }
    internal List<KeyValuePair<string, object>> Entrypoints { get; } = new List<KeyValuePair<string, object>>();
}
