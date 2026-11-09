using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Calculator), Priority = 500)]
public static class EarlyMixin
{
    [Inject("Add", At.Head)]
    public static void AddFirst(Calculator self, ref CallbackInfo ci, ref int result)
    {
        Record.Events.Add("add-first");
    }
}
