using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class OverwriteAttribute : Attribute
{
    public OverwriteAttribute(string method)
    {
        Method = method;
    }

    public string Method { get; }
}
