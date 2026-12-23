using Arc.Metadata;

namespace Arc.Mixin;

public sealed class ModSource
{
    public string Id { get; internal set; }
    public Module Module { get; internal set; }
    public int Order { get; internal set; }
}
