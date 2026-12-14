using System.Collections.Generic;

namespace Arc.Mixin;

public sealed class Injection
{
    public ModSource Mod;
    public uint Handler;
    public InjectionKind Kind;
    public At At;
    public string Method;
    public string Target;
    public int Ordinal;
    public bool After;
    public int Priority;
    public string TargetType;
    public string TargetAssembly;
    public uint TargetMethod;
    public List<string> WhenUsed;

    public string Where => Mod.Id + ": " + Mod.Module.MethodKey(Handler);
}
