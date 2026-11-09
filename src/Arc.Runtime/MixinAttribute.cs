using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class MixinAttribute : Attribute
{
    public MixinAttribute(Type target)
    {
        Target = target;
    }

    public MixinAttribute(string targetName)
    {
        TargetName = targetName;
    }

    public Type Target { get; }
    public string TargetName { get; }
    public int Priority { get; set; } = 1000;
}
