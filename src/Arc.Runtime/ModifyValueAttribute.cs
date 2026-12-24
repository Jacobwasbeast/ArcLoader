using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class ModifyValueAttribute : Attribute
{
    public ModifyValueAttribute(string method, string target)
    {
        Method = method;
        Target = target;
    }

    public string Method { get; }
    public string Target { get; }
    public int Ordinal { get; set; } = -1;
    public int MinMatches { get; set; } = 1;
    public int MaxMatches { get; set; } = int.MaxValue;
    public int ExpectedMatches { get; set; } = -1;
    public string From { get; set; }
    public string To { get; set; }
}
