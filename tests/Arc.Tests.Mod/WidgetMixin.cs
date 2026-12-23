using System.Runtime.CompilerServices;
using Arc.Tests.Target;

namespace Arc.Tests.Mod;

[Mixin(typeof(Widget))]
public static class WidgetMixin
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_name")]
    private static extern ref string Name(Widget widget);

    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern void Record(Widget widget, string message);

    [Inject(".ctor", At.Return)]
    public static void Built(Widget self, string name, ref CallbackInfo ci)
    {
        Record(self, "mixin saw " + Name(self));
    }

    [Inject("AddParts", At.Return)]
    public static void PartsAdded(Widget self, System.Collections.Generic.List<string> parts, ref CallbackInfo ci)
    {
        self.Log.Add("parts added " + parts.Count);
    }
}
