using System;
using System.IO;
using System.Linq;
using Arc.Loader;
using Arc.Metadata;

namespace Arc.Host.Tests;

[Collection("console")]
public sealed class EnumNamesTests
{
    private enum Tier
    {
        Low,
        High
    }

    private static string Named(Tier tier)
    {
        return "tier " + tier;
    }

    private static string Interpolated(Tier tier)
    {
        return $"tier {tier}";
    }

    private static bool Parsed(string text)
    {
        return Enum.TryParse(text, out Tier _);
    }

    private static string Numbered(Tier tier)
    {
        return "tier " + (int)tier + tier.Equals(Tier.Low);
    }

    private static string[] Report()
    {
        string path = typeof(EnumNamesTests).Assembly.Location;
        byte[] assembly = File.ReadAllBytes(path);
        var mod = new ModEntry
        {
            Manifest = new Manifest { Id = "probe", Assembly = Path.GetFileName(path) },
            Folder = Path.GetDirectoryName(path),
            Assembly = assembly
        };
        TextWriter original = Console.Error;
        var output = new StringWriter();
        Console.SetError(output);
        try
        {
            new EnumNames(mod, new Module(Image.Read("game", assembly)), new LaunchDiagnostics()).Report();
        }
        finally
        {
            Console.SetError(original);
        }

        return output.ToString().Split('\n').Where(line => line.Contains("EnumNamesTests")).ToArray();
    }

    [Fact]
    public void OnlyCodeThatNeedsEnumNamesIsReported()
    {
        string[] lines = Report();
        Assert.Equal(3, lines.Length);
        Assert.Equal(2, lines.Count(line => line.Contains("Tier becomes a number in text")));
        Assert.Single(lines, line => line.Contains("Enum.TryParse does not work"));
        Assert.All(lines, line => Assert.Matches(@"EnumNamesTests\.cs\(\d+,\d+\) : warning ARC033", line));
    }
}
