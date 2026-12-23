using System.Globalization;

namespace Arc.Loader;

public readonly struct SemVer
{
    private SemVer(int major, int minor, int patch, string pre, int precision)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Pre = pre;
        Precision = precision;
    }

    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public string Pre { get; }
    internal int Precision { get; }

    public static bool TryParse(string text, out SemVer version)
    {
        version = default;
        if (string.IsNullOrEmpty(text))
            return false;
        int plus = text.IndexOf('+');
        if (plus >= 0)
        {
            if (!ValidIdentifiers(text.Substring(plus + 1), false))
                return false;
            text = text.Substring(0, plus);
        }

        string pre = null;
        int dash = text.IndexOf('-');
        if (dash >= 0)
        {
            pre = text.Substring(dash + 1);
            if (!ValidIdentifiers(pre, true))
                return false;
            text = text.Substring(0, dash);
        }

        string[] parts = text.Split('.');
        if (parts.Length > 3)
            return false;
        int[] numbers = new int[3];
        for (int i = 0; i < parts.Length; ++i)
        {
            if (parts[i].Length > 1 && parts[i][0] == '0')
                return false;
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
                return false;
        }

        version = new SemVer(numbers[0], numbers[1], numbers[2], pre, parts.Length);
        return true;
    }

    private static bool ValidIdentifiers(string text, bool prerelease)
    {
        string[] parts = text.Split('.');
        for (int i = 0; i < parts.Length; ++i)
        {
            string part = parts[i];
            if (part.Length == 0 || (prerelease && part.Length > 1 && part[0] == '0' && Numeric(part)))
                return false;
            for (int j = 0; j < part.Length; ++j)
            {
                char c = part[j];
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-'))
                    return false;
            }
        }

        return true;
    }

    private static bool Numeric(string part)
    {
        for (int i = 0; i < part.Length; ++i)
            if (part[i] < '0' || part[i] > '9')
                return false;
        return true;
    }

    public static int Compare(SemVer a, SemVer b)
    {
        if (a.Major != b.Major)
            return a.Major.CompareTo(b.Major);
        if (a.Minor != b.Minor)
            return a.Minor.CompareTo(b.Minor);
        if (a.Patch != b.Patch)
            return a.Patch.CompareTo(b.Patch);
        if (a.Pre == b.Pre)
            return 0;
        if (a.Pre == null)
            return 1;
        if (b.Pre == null)
            return -1;

        string[] left = a.Pre.Split('.');
        string[] right = b.Pre.Split('.');
        for (int i = 0; i < left.Length && i < right.Length; ++i)
        {
            if (left[i] == right[i])
                continue;
            bool leftNumeric = Numeric(left[i]);
            bool rightNumeric = Numeric(right[i]);
            if (leftNumeric != rightNumeric)
                return leftNumeric ? -1 : 1;
            if (leftNumeric && left[i].Length != right[i].Length)
                return left[i].Length.CompareTo(right[i].Length);
            return string.CompareOrdinal(left[i], right[i]);
        }

        return left.Length.CompareTo(right.Length);
    }
}
