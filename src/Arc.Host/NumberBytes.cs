using System;

namespace Arc.Host;

internal sealed class NumberBytes
{
    private static readonly (string Type, string Method)[] s_nativeOrder =
    {
        ("System.BitConverter", "GetBytes"),
        ("System.BitConverter", "TryWriteBytes"),
        ("System.BitConverter", "ToInt"),
        ("System.BitConverter", "ToUInt"),
        ("System.BitConverter", "ToChar"),
        ("System.BitConverter", "ToHalf"),
        ("System.BitConverter", "ToSingle"),
        ("System.BitConverter", "ToDouble"),
        ("System.Runtime.InteropServices.MemoryMarshal", "AsBytes"),
        ("System.Runtime.InteropServices.MemoryMarshal", "Read"),
        ("System.Runtime.InteropServices.MemoryMarshal", "TryRead"),
        ("System.Runtime.InteropServices.MemoryMarshal", "Write"),
        ("System.Runtime.InteropServices.MemoryMarshal", "TryWrite")
    };

    private readonly ModCalls _calls;

    public NumberBytes(ModCalls calls)
    {
        _calls = calls;
    }

    public string Find(uint token)
    {
        return _calls.TryGetExternal(token, out string type, out string method) && Array.Exists(s_nativeOrder,
            call => type == call.Type && method.StartsWith(call.Method, StringComparison.Ordinal))
            ? type + "." + method
            : null;
    }
}
