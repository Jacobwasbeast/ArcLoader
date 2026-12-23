using Arc.Tests.Mod;

namespace Arc.Tests.Consumer;

public sealed class SideConsumer : IModInitializer, IClientModInitializer, IDedicatedServerModInitializer
{
    public void OnInitialize()
    {
        Log.Info("consumer", DisplayHelper.Read(3).ToString());
    }

    public void OnInitializeClient()
    {
        Log.Info("consumer", DisplayHelper.Read("label").ToString());
    }

    public void OnInitializeServer()
    {
        if (ArcLoader.Instance.IsModLoaded("optional"))
            OnInitializeClient();
    }
}
