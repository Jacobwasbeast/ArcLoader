using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Parameter)]
public sealed class LocalAttribute : Attribute
{
    public int Ordinal { get; set; }
    public int Index { get; set; } = -1;
}
