using System.Runtime.InteropServices;

namespace LibrarySelfTest;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public record struct Packed(byte Kind, int Id, short Level);
