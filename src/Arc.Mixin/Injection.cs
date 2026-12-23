using System.Collections.Generic;

namespace Arc.Mixin;

public sealed class Injection
{
    public ModSource Mod { get; internal set; }
    public uint Handler { get; internal set; }
    public InjectionKind Kind { get; internal set; }
    public At At { get; internal set; }
    public string Method { get; internal set; }
    public string Target { get; internal set; }
    public int Ordinal { get; internal set; }
    public bool After { get; internal set; }
    public int Priority { get; internal set; }
    public string TargetType { get; internal set; }
    public string TargetAssembly { get; internal set; }
    public uint TargetMethod { get; internal set; }
    public List<string> WhenUsed { get; internal set; }

    public string Where => Mod.Id + ": " + Mod.Module.MethodKey(Handler);
}
