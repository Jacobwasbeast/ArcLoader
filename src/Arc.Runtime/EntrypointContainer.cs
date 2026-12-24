namespace Arc;

public sealed class EntrypointContainer<T> where T : class
{
    internal EntrypointContainer(ModContainer provider, T entrypoint)
    {
        Provider = provider;
        Entrypoint = entrypoint;
    }

    public ModContainer Provider { get; }
    public T Entrypoint { get; }
}
