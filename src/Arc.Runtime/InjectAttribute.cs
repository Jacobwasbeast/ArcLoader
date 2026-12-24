using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class InjectAttribute : Attribute
{
    public InjectAttribute(string method, At at)
    {
        Method = method;
        At = at;
    }

    public string Method { get; }
    public At At { get; }
    public string Target { get; set; }
    public int Ordinal { get; set; } = -1;
    public int MinMatches { get; set; } = 1;
    public int MaxMatches { get; set; } = int.MaxValue;
    public int ExpectedMatches { get; set; } = -1;
    public string From { get; set; }
    public string To { get; set; }
    public bool After { get; set; }
}
