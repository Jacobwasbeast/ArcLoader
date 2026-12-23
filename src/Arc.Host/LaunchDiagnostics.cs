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
    private readonly string _path;
    private string _gameBuild;
    private IReadOnlyList<ModEntry> _candidates = Array.Empty<ModEntry>();
    private IReadOnlyList<ModEntry> _selected = Array.Empty<ModEntry>();

    public LaunchDiagnostics(string path = null)
    {
        _path = path;
    }

    public void ReportMatches(List<Injection> injections)
    {
        foreach (Injection injection in injections)
        {
            if (injection.ExpectedMatches < 0 || injection.ExpectedMatches == injection.MatchCount)
                continue;
            Warning("ARC013", injection.Where + " targeting " + injection.TargetType + "::" +
                  injection.Method + " expected " + injection.ExpectedMatches + " matches, found " +
                  injection.MatchCount, "Review the injection target and expected match count.");
        }
    }

    public void ReportPlan(LoadPlan plan, List<ModEntry> candidates, string gameBuild)
    {
        if (_path != null)
        {
            _gameBuild = gameBuild;
            _candidates = candidates;
            _selected = plan.Mods;
        }
        foreach (string warning in plan.Warnings)
            Warning("ARC010", warning, "Check the installed mod versions.");
        foreach (string error in plan.Errors)
            Error("ARC011", error, "Check the listed manifests, mod versions and dependencies.");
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
        Console.Error.WriteLine(source + " : " + severity + " " + code + ": " + message);
        if (_path != null)
            _issues.Add(new LaunchDiagnostic(severity, code, source, message, remedy));
    }

    public int Finish(int exitCode, bool server)
    {
        if (_path == null)
            return exitCode;
        var active = new HashSet<ModEntry>(_selected);
        var report = new
        {
            schemaVersion = 1,
            side = server ? "server" : "client",
            gameBuild = _gameBuild,
            loaderVersion = ArcVersion.Value,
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
            diagnostics = _issues
        };
        try
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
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
