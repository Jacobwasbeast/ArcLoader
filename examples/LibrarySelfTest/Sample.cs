using System.Runtime.InteropServices;

namespace LibrarySelfTest;

[StructLayout(LayoutKind.Sequential)]
public record struct Sample(int Id, short Level, float Weight) : IDescriber
{
    public string Describe<T>()
    {
        return typeof(T).Name + Id;
    }
}
