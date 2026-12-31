using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Arc.Loader;
using Arc.Mixin;

namespace Arc.Host;

internal sealed class LaunchDiagnostics
{
    private readonly List<LaunchDiagnostic> _issues = new();
    private readonly List<string> _lines = new();
    private readonly string _path;
    private string _gameBuild;
    private string _loaderVersion = ArcVersion.Value;
    private readonly List<HookMatch> _hooks;
    private IReadOnlyList<ModEntry> _candidates = Array.Empty<ModEntry>();
    private IReadOnlyList<ModEntry> _selected = Array.Empty<ModEntry>();

    public LaunchDiagnostics(string path = null)
    {
        _path = path;
        if (_path != null)
            _hooks = new List<HookMatch>();
    }

    public bool HasReport => _path != null;

    public IReadOnlyList<string> Problems =>
        _issues.Where(issue => issue.Severity == "error").Select(issue => issue.Message).ToList();

    public void RecordHooks(Arc.Metadata.Module game, WeaveResult result)
    {
        foreach (Injection hook in result.Injections)
            _hooks.Add(HookMatch.From(game, hook, true));
        foreach (Injection hook in result.Unused)
            _hooks.Add(HookMatch.From(game, hook, false));
    }

    public void ReportMatches(List<Injection> injections)
    {
        foreach (Injection injection in injections)
        {
            if (injection.SkippedReturns != 0 && injection.ExpectedMatches < 0)
                Warning("ARC028", injection.Where + " uses At.Tail, which misses " + injection.SkippedReturns +
                                  " of the " + (injection.SkippedReturns + 1) + " returns in " + injection.TargetType +
                                  "::" +
                                  injection.Method,
                    "Use At.Return, or set ExpectedMatches = 1 if only the last return is meant.");
            if (injection.ExpectedMatches < 0 || injection.ExpectedMatches == injection.MatchCount)
                continue;
            Warning("ARC013", injection.Where + " targeting " + injection.TargetType + "::" +
                              injection.Method + " expected " + injection.ExpectedMatches + " matches, found " +
                              injection.MatchCount, "Review the injection target and expected match count.");
        }
    }

    public void ReportPlan(LoadPlan plan, List<ModEntry> candidates, string gameBuild,
        string loaderVersion = ArcVersion.Value, string source = "ArcLoader")
    {
        if (_path != null)
        {
            _gameBuild = gameBuild;
            _loaderVersion = loaderVersion;
            _candidates = candidates;
            _selected = plan.Mods;
        }

        foreach (string warning in plan.Warnings)
            Warning("ARC010", warning, "Check the installed mod versions.", source);
        foreach (string error in plan.Errors)
            Error("ARC011", error, "Check the listed manifests, mod versions and dependencies.", source);
    }

    public void Warning(string code, string message, string remedy, string source = "ArcLoader")
    {
        Write("warning", code, message, remedy, source);
    }

    public void Error(string code, string message, string remedy, string source = "ArcLoader")
    {
        Write("error", code, message, remedy, source);
    }

    private void Write(string severity, string code, string message, string remedy, string source = "ArcLoader")
    {
        Print(source + " : " + severity + " " + code + ": " + message.TrimEnd('.') + ". " + remedy);
        _issues.Add(new LaunchDiagnostic(severity, code, source, message, remedy));
    }

    public void Print(string line)
    {
        Console.Error.WriteLine(line);
        _lines.Add(line);
    }

    public void SaveLog(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path, _lines);
            Console.Error.WriteLine("Saved to " + path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("ArcLoader : warning ARC018: Cannot write " + path + ". " + error.Message);
        }
    }

    public int Finish(int exitCode, bool server)
    {
        return Finish(exitCode, server ? "server" : "client");
    }

    public int Finish(int exitCode, string side)
    {
        if (_path == null)
            return exitCode;
        var active = new HashSet<ModEntry>(_selected);
        var report = new
        {
            schemaVersion = 1,
            side,
            gameBuild = _gameBuild,
            loaderVersion = _loaderVersion,
            exitCode,
            mods = _candidates.Select(entry => new
            {
                entry.Manifest.Id,
                entry.Manifest.Provides,
                entry.Manifest.Version,
                entry.Folder,
                active = active.Contains(entry),
                entry.Manifest.Environment
            }),
            loadOrder = _selected.Select(mod => mod.Manifest.Id),
            hooks = _hooks,
            diagnostics = _issues
        };
        try
        {
            var options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true
            };
            File.WriteAllText(_path, JsonSerializer.Serialize(report, options));
            Console.WriteLine("ArcLoader report: " + Path.GetFullPath(_path));
            return exitCode;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine("ArcLoader : error ARC018: Cannot write report " + _path + ". " + error.Message);
            return 2;
        }
    }
}
