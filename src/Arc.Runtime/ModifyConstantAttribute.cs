using System;

namespace Arc;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class ModifyConstantAttribute : Attribute
{
    public ModifyConstantAttribute(string method, int constant)
    {
        Method = method;
        Constant = constant;
    }

    public ModifyConstantAttribute(string method, long constant)
    {
        Method = method;
        Constant = constant;
    }

    public ModifyConstantAttribute(string method, float constant)
    {
        Method = method;
        Constant = constant;
    }

    public ModifyConstantAttribute(string method, double constant)
    {
        Method = method;
        Constant = constant;
    }

    public ModifyConstantAttribute(string method, string constant)
    {
        Method = method;
        Constant = constant;
    }

    public string Method { get; }
    public object Constant { get; }
    public int Ordinal { get; set; } = -1;
    public int MinMatches { get; set; } = 1;
    public int MaxMatches { get; set; } = int.MaxValue;
    public int ExpectedMatches { get; set; } = -1;
    public string From { get; set; }
    public string To { get; set; }
}
