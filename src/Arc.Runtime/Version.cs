using System;

namespace Arc;

public sealed class Version : IComparable<Version>
{
    private readonly bool _isNumbered;
    private readonly SemVer _number;

    public Version(string text)
    {
        FriendlyString = text ?? "";
        _isNumbered = SemVer.TryParse(FriendlyString, out _number);
    }

    public string FriendlyString { get; }

    public int CompareTo(Version other)
    {
        if (other == null)
            return 1;
        if (_isNumbered && other._isNumbered)
            return SemVer.Compare(_number, other._number);
        return _isNumbered == other._isNumbered
            ? string.CompareOrdinal(FriendlyString, other.FriendlyString)
            : _isNumbered.CompareTo(other._isNumbered);
    }

    public bool Satisfies(string range)
    {
        if (!VersionRange.Valid(range))
            throw new ArgumentException("\"" + range + "\" is not a version range like >=1.2.0", nameof(range));
        return VersionRange.Satisfies(FriendlyString, range);
    }

    public override string ToString()
    {
        return FriendlyString;
    }
}
