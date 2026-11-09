namespace Arc;

public struct CallbackInfo
{
    public bool Cancelled;

    public void Cancel()
    {
        Cancelled = true;
    }
}
