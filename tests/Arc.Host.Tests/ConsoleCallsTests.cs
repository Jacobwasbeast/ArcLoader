using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Arc.Loader;
using Arc.Metadata;

namespace Arc.Host.Tests;

[Collection("console")]
public sealed class ConsoleCallsTests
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

    private static async Task<int> Waited()
    {
        await Task.Delay(1);
        return Task.Run(() => 5).Result;
    }

    private static string[] Report(string code)
    {
        string path = typeof(ConsoleCallsTests).Assembly.Location;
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
            new ConsoleCalls(mod, new Module(Image.Read("game", assembly)), "Wii U", new LaunchDiagnostics())
                .Report();
        }
        finally
        {
            Console.SetError(original);
        }

        return output.ToString().Split('\n').Where(line => line.Contains("ConsoleCallsTests") && line.Contains(code)).ToArray();
    }

    [Fact]
    public void OnlyCodeThatNeedsEnumNamesIsReported()
    {
        string[] lines = Report("ARC033");
        Assert.Equal(3, lines.Length);
        Assert.Equal(2, lines.Count(line => line.Contains("Tier becomes a number in text")));
        Assert.Single(lines, line => line.Contains("Enum.TryParse does not work"));
        Assert.All(lines, line => Assert.Matches(@"ConsoleCallsTests\.cs\(\d+,\d+\) : warning ARC033", line));
    }

    [Fact]
    public void TasksAreReportedAtTheirLine()
    {
        string[] lines = Report("ARC034");
        Assert.Single(lines, line => line.Contains("System.Threading.Tasks.Task.Delay does not work on Wii U"));
        Assert.Single(lines, line => line.Contains("System.Threading.Tasks.Task.Run does not work on Wii U"));
        Assert.All(lines, line => Assert.Matches(@"ConsoleCallsTests\.cs\(\d+,\d+\) : warning ARC034", line));
    }
}
