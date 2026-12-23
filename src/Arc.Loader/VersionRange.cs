using System;

namespace Arc.Loader;

public static class VersionRange
{
    private static readonly string[] s_operators = { ">=", "<=", ">", "<", "=", "^", "~" };

    public static bool Valid(string range)
    {
        return Evaluate(default, range, out _);
    }

    public static bool Satisfies(string version, string range)
    {
        return SemVer.TryParse(version, out SemVer current) && Evaluate(current, range, out bool matches) && matches;
    }

    private static bool Evaluate(SemVer current, string range, out bool matches)
    {
        matches = false;
        if (string.IsNullOrEmpty(range) || range.IndexOf('\t') >= 0 || range.IndexOf('\n') >= 0 ||
            range.IndexOf('\r') >= 0)
            return false;

        int start = 0;
        while (true)
        {
            int end = range.IndexOf("||", start, StringComparison.Ordinal);
            string group = end < 0 ? range.Substring(start) : range.Substring(start, end - start);
            string[] terms = group.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (terms.Length == 0)
                return false;
            bool all = true;
            for (int i = 0; i < terms.Length; ++i)
            {
                if (!EvaluateTerm(current, terms[i], out bool match))
                    return false;
                all &= match;
            }

            matches |= all;
            if (end < 0)
                return true;
            start = end + 2;
        }
    }

    private static bool Wildcard(string text)
    {
        return text == "*" || text == "x" || text == "X";
    }

    private static bool EvaluateTerm(SemVer current, string term, out bool match)
    {
        match = false;
        string op = "=";
        for (int i = 0; i < s_operators.Length; ++i)
        {
            if (!term.StartsWith(s_operators[i], StringComparison.Ordinal))
                continue;
            op = s_operators[i];
            term = term.Substring(op.Length);
            break;
        }

        if (Wildcard(term))
        {
            match = true;
            return op == "=";
        }

        int dot = term.LastIndexOf('.');
        if (dot > 0 && Wildcard(term.Substring(dot + 1)) && term.IndexOf('-') < 0 && term.IndexOf('+') < 0)
        {
            if (op != "=" || !SemVer.TryParse(term.Substring(0, dot), out SemVer prefix) || prefix.Precision > 2)
                return false;
            match = current.Major == prefix.Major && (prefix.Precision == 1 || current.Minor == prefix.Minor);
            return true;
        }

        if (!SemVer.TryParse(term, out SemVer required))
            return false;
        int order = SemVer.Compare(current, required);
        switch (op)
        {
            case ">=": match = order >= 0; break;
            case "<=": match = order <= 0; break;
            case ">": match = order > 0; break;
            case "<": match = order < 0; break;
            case "^":
                match = order >= 0 && current.Major == required.Major &&
                        (required.Major != 0 || required.Precision == 1 ||
                         current.Minor == required.Minor && (required.Minor != 0 || required.Precision == 2 ||
                                                             current.Patch == required.Patch));
                break;
            case "~":
                match = order >= 0 && current.Major == required.Major &&
                        (required.Precision == 1 || current.Minor == required.Minor);
                break;
            default: match = order == 0; break;
        }

        return true;
    }
}
