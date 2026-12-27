using System;

namespace CallCoverage;

internal sealed record CoveredType(Type Type, string Value = null)
{
    public string Create()
    {
        return Value ?? Samples.Of(Type) ?? (Type.IsGenericType && !Type.IsInterface ? Samples.Collection(Type) : null);
    }
}
