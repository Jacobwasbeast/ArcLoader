using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class WhenUsedAttribute : Attribute
{
    public WhenUsedAttribute(string member)
    {
        Member = member;
    }

    public WhenUsedAttribute(Type type, string member = null)
    {
        Type = type;
        Member = member;
    }

    public Type Type { get; }
    public string Member { get; }
}
