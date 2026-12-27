using System;
using System.Globalization;
using Arc;

namespace LibrarySelfTest;

internal static class Results
{
    public const string LogName = "librarytest";
    private const int Longest = 90;

    public static int Count { get; private set; }

    public static void Add(string name, Func<object> call)
    {
        name = Shortened(name);
        Log.Info(LogName, "try " + name);
        string result;
        try
        {
            result = Convert.ToString(call(), CultureInfo.InvariantCulture);
        }
        catch (Exception error)
        {
            result = "threw " + error.GetType().FullName;
        }

        ++Count;
        Log.Info(LogName, name + " = " + Shortened(result.Replace("\n", "\\n")));
    }

    private static string Shortened(string text)
    {
        if (text.Length <= Longest)
            return text;
        uint sum = 0;
        foreach (char letter in text)
            sum = sum * 31 + letter;
        return text[..Longest] + "... " + text.Length + " letters, sum " + sum;
    }

    public static string Round(double value)
    {
        return value.ToString("F4", CultureInfo.InvariantCulture);
    }
}
