using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Arc.Loader;

public static class Json
{
    private const int MaxDepth = 64;

    public static object Parse(string text)
    {
        int at = 0;
        object value = ParseValue(text, ref at, 0);
        SkipSpace(text, ref at);
        if (at != text.Length)
            throw new JsonException("unexpected text after the value at " + Where(text, at));
        return value;
    }

    public static string Write(object value)
    {
        StringBuilder text = new StringBuilder();
        WriteValue(text, value);
        return text.ToString();
    }

    private static void WriteValue(StringBuilder text, object value)
    {
        if (value is string s)
            WriteString(text, s);
        else if (value is bool flag)
            text.Append(flag ? "true" : "false");
        else if (value is double number)
            text.Append(number.ToString("R", CultureInfo.InvariantCulture));
        else if (value is List<object> list)
        {
            text.Append('[');
            for (int i = 0; i < list.Count; ++i)
            {
                if (i != 0)
                    text.Append(',');
                WriteValue(text, list[i]);
            }

            text.Append(']');
        }
        else if (value is Dictionary<string, object> members)
        {
            text.Append('{');
            bool first = true;
            foreach (KeyValuePair<string, object> member in members)
            {
                if (!first)
                    text.Append(',');
                first = false;
                WriteString(text, member.Key);
                text.Append(':');
                WriteValue(text, member.Value);
            }

            text.Append('}');
        }
        else
            text.Append("null");
    }

    private static void WriteString(StringBuilder text, string value)
    {
        text.Append('"');
        for (int i = 0; i < value.Length; ++i)
        {
            char c = value[i];
            if (c == '"' || c == '\\')
                text.Append('\\').Append(c);
            else if (c < ' ')
                text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else
                text.Append(c);
        }

        text.Append('"');
    }

    private static string Where(string text, int at)
    {
        int line = 1;
        int col = 1;
        for (int i = 0; i < at && i < text.Length; ++i)
        {
            if (text[i] == '\n')
            {
                ++line;
                col = 1;
            }
            else
                ++col;
        }
        return "line " + line + " column " + col;
    }

    private static void SkipSpace(string text, ref int at)
    {
        while (at < text.Length)
        {
            char c = text[at];
            if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                ++at;
            else if (c == '/' && at + 1 < text.Length && text[at + 1] == '/')
            {
                while (at < text.Length && text[at] != '\n')
                    ++at;
            }
            else
                break;
        }
    }

    private static object ParseValue(string text, ref int at, int depth)
    {
        SkipSpace(text, ref at);
        if (at >= text.Length)
            throw new JsonException("unexpected end of text");
        char c = text[at];
        if (depth >= MaxDepth && (c == '{' || c == '['))
            throw new JsonException("nesting exceeds " + MaxDepth + " at " + Where(text, at));
        if (c == '{')
            return ParseObject(text, ref at, depth + 1);
        if (c == '[')
            return ParseArray(text, ref at, depth + 1);
        if (c == '"')
            return ParseString(text, ref at);
        if (c == 't' && Match(text, at, "true"))
        {
            at += 4;
            return true;
        }
        if (c == 'f' && Match(text, at, "false"))
        {
            at += 5;
            return false;
        }
        if (c == 'n' && Match(text, at, "null"))
        {
            at += 4;
            return null;
        }
        if (c == '-' || (c >= '0' && c <= '9'))
            return ParseNumber(text, ref at);
        throw new JsonException("unexpected '" + c + "' at " + Where(text, at));
    }

    private static bool Match(string text, int at, string word)
    {
        return at + word.Length <= text.Length && string.CompareOrdinal(text, at, word, 0, word.Length) == 0;
    }

    private static Dictionary<string, object> ParseObject(string text, ref int at, int depth)
    {
        Dictionary<string, object> result = new Dictionary<string, object>();
        ++at;
        SkipSpace(text, ref at);
        if (at < text.Length && text[at] == '}')
        {
            ++at;
            return result;
        }
        while (true)
        {
            SkipSpace(text, ref at);
            if (at >= text.Length || text[at] != '"')
                throw new JsonException("expected a key at " + Where(text, at));
            int keyStart = at;
            string key = ParseString(text, ref at);
            if (result.ContainsKey(key))
                throw new JsonException("duplicate key '" + key + "' at " + Where(text, keyStart));
            SkipSpace(text, ref at);
            if (at >= text.Length || text[at] != ':')
                throw new JsonException("expected ':' at " + Where(text, at));
            ++at;
            result[key] = ParseValue(text, ref at, depth);
            SkipSpace(text, ref at);
            if (at < text.Length && text[at] == ',')
            {
                ++at;
                continue;
            }
            if (at < text.Length && text[at] == '}')
            {
                ++at;
                return result;
            }
            throw new JsonException("expected ',' or '}' at " + Where(text, at));
        }
    }

    private static List<object> ParseArray(string text, ref int at, int depth)
    {
        List<object> result = new List<object>();
        ++at;
        SkipSpace(text, ref at);
        if (at < text.Length && text[at] == ']')
        {
            ++at;
            return result;
        }
        while (true)
        {
            result.Add(ParseValue(text, ref at, depth));
            SkipSpace(text, ref at);
            if (at < text.Length && text[at] == ',')
            {
                ++at;
                continue;
            }
            if (at < text.Length && text[at] == ']')
            {
                ++at;
                return result;
            }
            throw new JsonException("expected ',' or ']' at " + Where(text, at));
        }
    }

    private static string ParseString(string text, ref int at)
    {
        StringBuilder sb = new StringBuilder();
        ++at;
        while (true)
        {
            if (at >= text.Length)
                throw new JsonException("unterminated string");
            char c = text[at++];
            if (c < ' ')
                throw new JsonException("unescaped control character at " + Where(text, at - 1));
            if (c == '"')
                return sb.ToString();
            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }
            if (at >= text.Length)
                throw new JsonException("unterminated escape");
            char e = text[at++];
            switch (e)
            {
                case '"':
                    sb.Append('"');
                    break;
                case '\\':
                    sb.Append('\\');
                    break;
                case '/':
                    sb.Append('/');
                    break;
                case 'b':
                    sb.Append('\b');
                    break;
                case 'f':
                    sb.Append('\f');
                    break;
                case 'n':
                    sb.Append('\n');
                    break;
                case 'r':
                    sb.Append('\r');
                    break;
                case 't':
                    sb.Append('\t');
                    break;
                case 'u':
                {
                    if (at + 4 > text.Length)
                        throw new JsonException("bad unicode escape");
                    int v = 0;
                    for (int i = 0; i < 4; ++i)
                    {
                        char h = text[at + i];
                        int d = h >= '0' && h <= '9' ? h - '0' : h >= 'a' && h <= 'f' ? h - 'a' + 10 : h >= 'A' && h <= 'F' ? h - 'A' + 10 : -1;
                        if (d < 0)
                            throw new JsonException("bad unicode escape");
                        v = v * 16 + d;
                    }
                    at += 4;
                    sb.Append((char)v);
                    break;
                }
                default:
                    throw new JsonException("bad escape \\" + e);
            }
        }
    }

    private static void Digits(string text, ref int at)
    {
        int start = at;
        while (at < text.Length && text[at] >= '0' && text[at] <= '9')
            ++at;
        if (at == start)
            throw new JsonException("expected a digit at " + Where(text, at));
    }

    private static double ParseNumber(string text, ref int at)
    {
        int start = at;
        if (text[at] == '-')
            ++at;
        if (at < text.Length && text[at] == '0')
            ++at;
        else
            Digits(text, ref at);
        if (at < text.Length && text[at] == '.')
        {
            ++at;
            Digits(text, ref at);
        }
        if (at < text.Length && (text[at] == 'e' || text[at] == 'E'))
        {
            ++at;
            if (at < text.Length && (text[at] == '+' || text[at] == '-'))
                ++at;
            Digits(text, ref at);
        }
        return double.Parse(text.Substring(start, at - start), NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
