using System.Collections.Generic;

namespace Arc.Mixin;

public sealed class WeaveResult
{
    public byte[] Image;
    public List<uint> ChangedMethods = new List<uint>();
    public List<Injection> Injections = new List<Injection>();
    public List<Injection> Unused = new List<Injection>();
    public List<string> Errors = new List<string>();
    public bool Ok => Errors.Count == 0;
}
