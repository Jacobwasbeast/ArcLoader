using System.Collections.Generic;

namespace Arc.Loader;

public sealed class WovenAssembly
{
    public string Name;
    public byte[] Image;
    public List<uint> ChangedMethods = new List<uint>();

    public bool Changed => ChangedMethods.Count != 0;
}
