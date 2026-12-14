using System.Collections.Generic;
using Arc.Mixin;

namespace Arc.Loader;

public sealed class WeaveSetResult
{
    public List<WovenAssembly> Assemblies = new List<WovenAssembly>();
    public List<Injection> Injections = new List<Injection>();
    public List<Injection> Unused = new List<Injection>();
    public List<string> Errors = new List<string>();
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
