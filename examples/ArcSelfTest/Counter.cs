using System;

namespace ArcSelfTest;

public sealed class Counter
{
    private int mValue;

    public event Action<int> Changed;

    public void Add(int v)
    {
        mValue += v;
        Changed?.Invoke(v);
    }
}
