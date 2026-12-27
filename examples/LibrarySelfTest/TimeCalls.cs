using System;
using System.Diagnostics;
using System.Globalization;

namespace LibrarySelfTest;

internal static class TimeCalls
{
    public static void Run()
    {
        Results.Add("DateTime format",
            () => new DateTime(2026, 12, 26, 13, 5, 9).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        Results.Add("DateTime names",
            () => new DateTime(2026, 12, 26).ToString("dddd d MMMM", CultureInfo.InvariantCulture));
        Results.Add("DateTime arithmetic",
            () => (new DateTime(2024, 2, 28).AddDays(2) - new DateTime(2024, 1, 1)).TotalHours);
        Results.Add("DateTimeOffset", () => DateTimeOffset.FromUnixTimeSeconds(1000000000).ToUnixTimeMilliseconds());
        Results.Add("DateOnly and TimeOnly", () => new DateOnly(2026, 12, 26).DayNumber + new TimeOnly(13, 5).Hour);
        Results.Add("TimeSpan",
            () => TimeSpan.FromSeconds(3725.5).ToString("c") + TimeSpan.Parse("01:02:03").TotalSeconds);
        Results.Add("clock year is sane", () => DateTime.UtcNow.Year > 2000);
        Results.Add("Stopwatch", () => Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp()).TotalSeconds < 5);
    }
}
