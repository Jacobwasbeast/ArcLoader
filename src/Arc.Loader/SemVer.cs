namespace Arc.Loader;

public struct SemVer
{
    public int Major;
    public int Minor;
    public int Patch;
    public string Pre;

    public static bool TryParse(string text, out SemVer v)
    {
        v = new SemVer();
        if (string.IsNullOrEmpty(text))
            return false;
        string core = text;
        int dash = text.IndexOf('-');
        if (dash >= 0)
        {
            v.Pre = text.Substring(dash + 1);
            core = text.Substring(0, dash);
        }
        int plus = core.IndexOf('+');
        if (plus >= 0)
            core = core.Substring(0, plus);
        string[] parts = core.Split('.');
        if (parts.Length < 1 || parts.Length > 3)
            return false;
        int[] nums = new int[3];
        for (int i = 0; i < parts.Length; ++i)
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out nums[i]))
                return false;
        v.Major = nums[0];
        v.Minor = nums[1];
        v.Patch = nums[2];
        return true;
    }

    public static int Compare(SemVer a, SemVer b)
    {
        if (a.Major != b.Major)
            return a.Major < b.Major ? -1 : 1;
        if (a.Minor != b.Minor)
            return a.Minor < b.Minor ? -1 : 1;
        if (a.Patch != b.Patch)
            return a.Patch < b.Patch ? -1 : 1;
        if (a.Pre == b.Pre)
            return 0;
        if (a.Pre == null)
            return 1;
        if (b.Pre == null)
            return -1;
        return string.CompareOrdinal(a.Pre, b.Pre) < 0 ? -1 : 1;
    }
}
