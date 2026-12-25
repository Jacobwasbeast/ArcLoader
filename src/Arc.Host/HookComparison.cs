using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Arc.Host;

internal static class HookComparison
{
    private sealed record Report(int SchemaVersion, string Side, string GameBuild, int? ExitCode, HookMatch[] Hooks);

    public static int Run(string previous, string current)
    {
        try
        {
            Report before = Read(previous);
            Report after = Read(current);
            if (before.Side != after.Side)
                throw new InvalidDataException("Compare reports for the same side. Found " + before.Side + " and " + after.Side + ".");

            var counts = new Dictionary<HookMatch, int>();
            Count(counts, before.Hooks, -1);
            Count(counts, after.Hooks, 1);
            Console.WriteLine(before.Side + " hooks: " + before.GameBuild + " -> " + after.GameBuild);
            int changes = 0;
            foreach (var pair in counts.Where(pair => pair.Value != 0)
                         .OrderBy(pair => pair.Key.Mod, StringComparer.Ordinal)
                         .ThenBy(pair => pair.Key.Handler, StringComparer.Ordinal)
                         .ThenBy(pair => pair.Value))
            {
                int count = Math.Abs(pair.Value);
                string marker = pair.Value < 0 ? "- " : "+ ";
                Console.WriteLine(marker + (count == 1 ? "" : count + "x ") + pair.Key);
                changes += count;
            }

            if (changes == 0)
            {
                Console.WriteLine("Hook selections match.");
                return 0;
            }

            Console.Error.WriteLine("ArcLoader : error ARC023: Hook selections changed. Review the removed (-) and added (+) bindings.");
            return 4;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            Console.Error.WriteLine("ArcLoader : error ARC018: " + error.Message);
            return 2;
        }
    }

    private static void Count(Dictionary<HookMatch, int> counts, HookMatch[] hooks, int direction)
    {
        foreach (var hook in hooks)
        {
            counts.TryGetValue(hook, out int count);
            counts[hook] = count + direction;
        }
    }

    private static Report Read(string path)
    {
        using var file = File.OpenRead(path);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true };
        Report report;
        try
        {
            report = JsonSerializer.Deserialize<Report>(file, options);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Cannot read hook details in " + path +
                                           ". Regenerate the report with ArcLoader 0.9 or later using --report.", error);
        }
        if (report == null || report.SchemaVersion != 1 || report.ExitCode != 0 ||
            (report.Side is not ("client" or "server") && ConsoleDevice.Find(report.Side) == null) || string.IsNullOrEmpty(report.GameBuild) ||
            report.Hooks == null || report.Hooks.Any(hook => hook == null || string.IsNullOrEmpty(hook.Mod) ||
            string.IsNullOrEmpty(hook.Handler) || string.IsNullOrEmpty(hook.Target) || hook.Matches < 0 ||
            hook.Selected < 0 || hook.Selected > hook.Matches))
            throw new InvalidDataException("Expected a successful installation check with hook details in " + path + ".");
        return report;
    }
}
