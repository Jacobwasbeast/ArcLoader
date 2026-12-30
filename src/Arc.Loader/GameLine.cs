using System;
using Arc.Metadata;

namespace Arc.Loader;

internal static class GameLine
{
    public const string First = "1.16";
    private const string GameAssembly = "ConsolesForever";
    private static readonly char[] s_separators = { ' ', '|' };
    private static readonly char[] s_operators = { '>', '=', '^', '~' };

    public static string Of(string version)
    {
        return SemVer.TryParse(version, out SemVer number) ? Name(number.Major, number.Minor) : null;
    }

    public static string MadeFor(ModEntry mod)
    {
        return FromAssembly(mod) ?? FromManifest(mod.Manifest);
    }

    public static bool IsOlder(string line, string running)
    {
        return SemVer.TryParse(line, out SemVer made) && SemVer.TryParse(running, out SemVer current) &&
               SemVer.Compare(made, current) < 0;
    }

    private static string FromAssembly(ModEntry mod)
    {
        if (mod.Assembly == null)
            return null;
        try
        {
            Image image = Image.Read(mod.Manifest.Id, mod.Assembly);
            for (uint i = 1; i <= image.RowCount(TableId.AssemblyRef); ++i)
            {
                uint[] reference = image.Row(TableId.AssemblyRef, i);
                if (image.String(reference[6]).StartsWith(GameAssembly, StringComparison.Ordinal))
                    return Name((int)reference[0], (int)reference[1]);
            }
        }
        catch (Exception error) when (error is MetadataException or IndexOutOfRangeException)
        {
            return null;
        }

        return null;
    }

    private static string FromManifest(Manifest manifest)
    {
        string lowest = null;
        foreach (ModDependency dependency in manifest.Depends)
        {
            if (dependency.ModId != BuiltInMods.GameId || dependency.Kind != DependencyKind.Required)
                continue;
            foreach (string term in dependency.Range.Split(s_separators, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = Of(WithoutWildcard(term.TrimStart(s_operators)));
                if (line != null && (lowest == null || IsOlder(line, lowest)))
                    lowest = line;
            }
        }

        return lowest;
    }

    private static string WithoutWildcard(string version)
    {
        return version.EndsWith(".x", StringComparison.OrdinalIgnoreCase) ||
               version.EndsWith(".*", StringComparison.Ordinal)
            ? version.Substring(0, version.Length - 2)
            : version;
    }

    private static string Name(int major, int minor)
    {
        string line = major + "." + minor;
        return IsOlder(line, First) ? First : line;
    }
}
