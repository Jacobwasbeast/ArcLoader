using System;

namespace LibrarySelfTest;

public sealed record Entry(string Name, int Score) : IComparable<Entry>
{
    public int CompareTo(Entry other)
    {
        return Score.CompareTo(other.Score);
    }
}
