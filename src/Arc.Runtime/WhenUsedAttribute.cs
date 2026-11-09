using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class WhenUsedAttribute : Attribute
{
    public WhenUsedAttribute(string member)
    {
        Member = member;
    }

    public string Member { get; }
}
