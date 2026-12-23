namespace Arc;

public struct CallbackInfo
{
    public bool Cancelled { get; private set; }

    public void Cancel()
    {
        Cancelled = true;
    }
}
