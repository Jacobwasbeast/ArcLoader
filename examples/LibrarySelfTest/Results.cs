using System;
using System.Globalization;
using Arc;

namespace LibrarySelfTest;

internal static class Results
{
    public const string LogName = "librarytest";

    public static int Count { get; private set; }

    public static void Add(string name, Func<object> call)
    {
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
        Log.Info(LogName, name + " = " + result);
    }

    public static string Round(double value)
    {
        return value.ToString("F4", CultureInfo.InvariantCulture);
    }
}
