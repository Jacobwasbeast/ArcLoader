using System;

namespace ArcSelfTest;

public sealed class TestException : Exception
{
    public TestException(int code) : base("test " + code)
    {
        Code = code;
    }

    public int Code { get; }
}
