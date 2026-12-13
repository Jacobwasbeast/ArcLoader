namespace Arc.Game;

[Mixin("ConsolesForever.Core.Globals")]
public static class LoaderHooks
{
    [Inject("MinecraftWorld_RunStaticCtors", At.Tail)]
    public static void AfterStaticCtors(ref CallbackInfo ci)
    {
        if (!ModLoader.HasLog)
            ModLoader.SetLog(new GameLogSink());
        ModLoader.InitializeAll();
    }
}
