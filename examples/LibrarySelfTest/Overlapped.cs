using System.Runtime.InteropServices;

namespace LibrarySelfTest;

[StructLayout(LayoutKind.Explicit, Size = 16)]
public struct Overlapped
{
    [field: FieldOffset(0)]
    public float Number { get; set; }

    [field: FieldOffset(0)]
    public int Bits { get; set; }

    [field: FieldOffset(8)]
    public short Late { get; set; }
}
