using System.Collections.Generic;

namespace Arc.Mixin;

internal sealed class ModCondition
{
    private readonly string _modId;
    private readonly bool _absent;

    public ModCondition(string modId, bool absent)
    {
        _modId = modId;
        _absent = absent;
    }

    public bool Holds(ICollection<string> loaded)
    {
        return loaded.Contains(_modId) != _absent;
    }
}
