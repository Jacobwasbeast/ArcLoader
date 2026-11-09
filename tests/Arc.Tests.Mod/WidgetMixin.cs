using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Widget))]
public static class WidgetMixin
{
    [Inject(".ctor", At.Return)]
    public static void Built(Widget self, string name, ref CallbackInfo ci)
    {
        self.Log.Add("mixin saw " + self.Name);
    }
}
