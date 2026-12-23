using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class InjectionGroupAttribute : Attribute
{
    public InjectionGroupAttribute(string name)
    {
        Name = name;
    }

    public string Name { get; }
    public int MinMatches { get; set; } = 1;
    public int MaxMatches { get; set; } = int.MaxValue;
}
