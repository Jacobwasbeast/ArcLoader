using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class WhenLoadedAttribute : Attribute
{
    public WhenLoadedAttribute(string modId)
    {
        ModId = modId;
    }

    public string ModId { get; }
    public bool Absent { get; set; }
}
