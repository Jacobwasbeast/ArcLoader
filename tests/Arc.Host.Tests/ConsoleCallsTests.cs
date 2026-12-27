using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
        return SHA256.HashData(new byte[1]).Length;
    }

    private static byte[] Encrypted(Aes aes)
    {
        return aes.EncryptCbc(new byte[1], aes.IV);
    }

    private static Task Saved(string path)
    {
        if (File.Exists(path))
            File.WriteAllText(path, File.ReadAllText(path));
        return File.WriteAllTextAsync(path, "");
    }

    private static byte[] Packed(int number)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, number);
        return BitConverter.ToString(bytes).Length > 0 ? BitConverter.GetBytes(number) : bytes;
    }

    private static string[] Report(string code, string device = "wiiu")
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
            new ConsoleCalls(mod, new Module(Image.Read("game", assembly)), ConsoleDevice.Find(device),
                new LaunchDiagnostics()).Report();
            FileWrites.Report(mod, new LaunchDiagnostics());
            TestedCalls.Report(mod, "Wii U", new LaunchDiagnostics());
        }
        finally
        {
            Console.SetError(original);
        }

        return output.ToString().Split('\n').Where(line => line.Contains("ConsoleCallsTests") && line.Contains(code))
            .ToArray();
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
    public void CallsNobodyTestedOnAConsoleAreReportedAtTheirLine()
    {
        string[] lines = Report("ARC037");
        Assert.Single(lines, line => line.Contains("SymmetricAlgorithm::EncryptCbc(") &&
                                     line.Contains("is not known to work on Wii U"));
        Assert.DoesNotContain(lines, line => line.Contains("System.IO.File::Exists(string)"));
        Assert.All(lines, line => Assert.Matches(@"ConsoleCallsTests\.cs\(\d+,\d+\) : warning ARC037", line));
    }

    [Fact]
    public void BytesInTheOrderOfTheConsoleAreReportedOnWiiUOnly()
    {
        string line = Assert.Single(Report("ARC036"));
        Assert.Contains("System.BitConverter.GetBytes gives the bytes of a number in reverse on Wii U", line);
        Assert.Matches(@"ConsoleCallsTests\.cs\(\d+,\d+\) : warning ARC036", line);
        Assert.Empty(Report("ARC036", "switch2"));
    }

    [Fact]
    public void WritingAFileOnTheGameThreadIsReportedAtItsLine()
    {
        string line = Assert.Single(Report("ARC035"));
        Assert.Contains("System.IO.File.WriteAllText holds up the game", line);
        Assert.Matches(@"ConsoleCallsTests\.cs\(\d+,\d+\) : warning ARC035", line);
    }
}
