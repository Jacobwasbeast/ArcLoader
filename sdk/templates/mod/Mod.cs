using Arc;
using Arc.Api.Event.Lifecycle;

namespace ArcStarter;

public sealed class Mod : IModInitializer
{
    public void OnInitialize()
    {
        ServerLifecycleEvents.ServerStarted.Register(server => Log.Info("arc-starter", "Server started"));
    }
}
