using System.Runtime.CompilerServices;
using Arc.Tests.Target;

namespace Arc.Tests.BadRedirect;

public static class BrokenAccess
{
    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    public static extern ref Widget Create(string name);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_oldName")]
    public static extern ref string Name(Widget widget);

    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    public static extern void Record(Widget widget, int code);
}
