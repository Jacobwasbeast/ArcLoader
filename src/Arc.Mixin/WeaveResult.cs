using System.Collections.Generic;

namespace Arc.Mixin;

public sealed class WeaveResult
{
    public byte[] Image { get; internal set; }
    public List<uint> ChangedMethods { get; } = new List<uint>();
    public List<Injection> Injections { get; } = new List<Injection>();
    public List<Injection> Unused { get; } = new List<Injection>();
    public List<string> Errors { get; } = new List<string>();
    public bool Ok => Errors.Count == 0;
}
