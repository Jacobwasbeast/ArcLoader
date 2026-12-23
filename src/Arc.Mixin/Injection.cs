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
    public int MinMatches { get; internal set; } = 1;
    public int MaxMatches { get; internal set; } = int.MaxValue;
    public int ExpectedMatches { get; internal set; } = -1;
    public int MatchCount { get; private set; }
    public bool After { get; internal set; }
    public int Priority { get; internal set; }
    public string TargetType { get; internal set; }
    public string TargetAssembly { get; internal set; }
    public uint TargetMethod { get; internal set; }
    public List<string> WhenUsed { get; internal set; }

    internal bool Selects(int index)
    {
        return Ordinal < 0 || Ordinal == index;
    }

    internal void CheckMatches(int count)
    {
        MatchCount = count;
        string selector = Target ?? At.ToString();
        if (MinMatches < 0 || MaxMatches < MinMatches || ExpectedMatches < -1 || Ordinal < -1)
            throw new WeaveException(Where + ": invalid match limits for " + selector);
        if (count < MinMatches)
            throw new WeaveException(Where + ": " + selector + " matched " + count + ", minimum is " + MinMatches);
        if (count > MaxMatches)
            throw new WeaveException(Where + ": " + selector + " matched " + count + ", maximum is " + MaxMatches);
        if (Ordinal >= count && count != 0)
            throw new WeaveException(Where + ": " + selector + " matched " + count + ", ordinal " + Ordinal +
                                     " is out of range");
    }

    public string Where => Mod.Id + ": " + Mod.Module.MethodKey(Handler);
}
