using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LibraryCoverage;

internal static class Answers
{
    private const int Longest = 24;

    public static string Text(object value)
    {
        return value switch
        {
            null => "null",
            float number => number.ToString("G6", CultureInfo.InvariantCulture),
            double number => number.ToString("G10", CultureInfo.InvariantCulture),
            char letter => ((int)letter).ToString(CultureInfo.InvariantCulture),
            string text => text.Replace("\n", "\\n").Replace("\r", "\\r").Replace("\0", ""),
            MemoryStream stream => Convert.ToHexString(stream.ToArray()) + "@" + stream.Position,
            BinaryWriter writer => Text(writer.BaseStream),
            BinaryReader reader => Text(reader.BaseStream),
            Exception error => error.GetType().Name,
            Enum number => Convert.ToInt64(number).ToString(CultureInfo.InvariantCulture),
            ConcurrentDictionary<string, int> pairs => Text(pairs.OrderBy(pair => pair.Key, StringComparer.Ordinal)),
            IEnumerable items => "[" + string.Join(" ", items.Cast<object>().Take(Longest).Select(Text)) + "]",
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => Named(value)
        };
    }

    private static string Named(object value)
    {
        string text = value.ToString();
        string type = value.GetType().Namespace + ".";
        return text.StartsWith(type, StringComparison.Ordinal) ? value.GetType().Name : text;
    }
}
