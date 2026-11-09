using System;

namespace ArcSelfTest;

public sealed class Disposer : IDisposable
{
    public bool Used;
    public bool Disposed;

    public void Dispose()
    {
        Disposed = true;
    }
}
