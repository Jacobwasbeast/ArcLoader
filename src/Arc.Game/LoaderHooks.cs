namespace Arc.Game;

[Mixin("ConsolesForever.Core.MinecraftApp")]
public static class LoaderHooks
{
    [Inject("MinecraftWorldRunStaticCtors", At.Tail)]
    public static void AfterStaticCtors(ref CallbackInfo ci)
    {
        if (!ModLoader.HasLog)
            ModLoader.SetLog(new GameLogSink());
        ModLoader.InitializeAll();
    }
}
