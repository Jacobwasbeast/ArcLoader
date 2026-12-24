using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class ModifyArgumentAttribute : Attribute
{
    public ModifyArgumentAttribute(string method, string target, int argument)
    {
        Method = method;
        Target = target;
        Argument = argument;
    }

    public string Method { get; }
    public string Target { get; }
    public int Argument { get; }
    public int Ordinal { get; set; } = -1;
    public int MinMatches { get; set; } = 1;
    public int MaxMatches { get; set; } = int.MaxValue;
    public int ExpectedMatches { get; set; } = -1;
    public string From { get; set; }
    public string To { get; set; }
}
