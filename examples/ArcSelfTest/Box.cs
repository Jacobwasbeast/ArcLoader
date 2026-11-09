using System;

namespace ArcSelfTest;

public sealed class Box<T>
{
    public Box(T value)
    {
        Value = value;
    }

    public T Value { get; }

    public Box<T> Map(Func<T, T> f)
    {
        return new Box<T>(f(Value));
    }
}
