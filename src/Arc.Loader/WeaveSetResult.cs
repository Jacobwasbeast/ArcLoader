using System.Collections.Generic;
using Arc.Mixin;

namespace Arc.Loader;

public sealed class WeaveSetResult
{
    public List<WovenAssembly> Assemblies { get; } = new List<WovenAssembly>();
    public List<Injection> Injections { get; } = new List<Injection>();
    public List<Injection> Unused { get; } = new List<Injection>();
    public List<string> Errors { get; } = new List<string>();
    public bool Ok => Errors.Count == 0;

    public int ChangedMethodCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Assemblies.Count; ++i)
                count += Assemblies[i].ChangedMethods.Count;
            return count;
        }
    }
}
