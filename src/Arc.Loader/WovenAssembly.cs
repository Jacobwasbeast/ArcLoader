using System.Collections.Generic;

namespace Arc.Loader;

public sealed class WovenAssembly
{
    public string Name { get; init; }
    public byte[] Image { get; init; }
    public List<uint> ChangedMethods { get; init; } = new List<uint>();

    public bool Changed => ChangedMethods.Count != 0;
}
