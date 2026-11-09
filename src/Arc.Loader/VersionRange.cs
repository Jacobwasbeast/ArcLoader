namespace Arc.Loader;

public static class VersionRange
{
    public static bool Valid(string range)
    {
        string[] parts = range.Split(' ');
        for (int i = 0; i < parts.Length; ++i)
        {
            string p = parts[i].Trim();
            if (p.Length == 0 || p == "*")
                continue;
            if (!SemVer.TryParse(StripOp(p, out _), out _))
                return false;
        }
        return true;
    }

    private static string StripOp(string p, out string op)
    {
        string[] ops = { ">=", "<=", ">", "<", "=", "^", "~" };
        for (int i = 0; i < ops.Length; ++i)
            if (p.StartsWith(ops[i]))
            {
                op = ops[i];
                return p.Substring(ops[i].Length);
            }
        op = "=";
        return p;
    }

    public static bool Satisfies(string version, string range)
    {
        if (!SemVer.TryParse(version, out SemVer v))
            return false;
        string[] parts = range.Split(' ');
        for (int i = 0; i < parts.Length; ++i)
        {
            string p = parts[i].Trim();
            if (p.Length == 0 || p == "*")
                continue;
            SemVer.TryParse(StripOp(p, out string op), out SemVer want);
            int c = SemVer.Compare(v, want);
            bool ok;
            switch (op)
            {
                case ">=": ok = c >= 0; break;
                case "<=": ok = c <= 0; break;
                case ">": ok = c > 0; break;
                case "<": ok = c < 0; break;
                case "^": ok = c >= 0 && v.Major == want.Major && (want.Major != 0 || v.Minor == want.Minor); break;
                case "~": ok = c >= 0 && v.Major == want.Major && v.Minor == want.Minor; break;
                default: ok = c == 0; break;
            }
            if (!ok)
                return false;
        }
        return true;
    }
}
