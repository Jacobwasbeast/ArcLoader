using Arc.Loader;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class ConsoleCalls
{
    private readonly ModCalls _calls;
    private readonly EnumNames _enumNames;
    private readonly MissingLibraries _missingLibraries;
    private readonly string _console;
    private readonly LaunchDiagnostics _diagnostics;

    public ConsoleCalls(ModEntry mod, Module game, string console, LaunchDiagnostics diagnostics)
    {
        _calls = new ModCalls(mod);
        _enumNames = new EnumNames(_calls.Module, game);
        _missingLibraries = new MissingLibraries(_calls);
        _console = console;
        _diagnostics = diagnostics;
    }

    public void Report()
    {
        _calls.Visit(Report);
    }

    private void Report(ModCall call)
    {
        string enumProblem = _enumNames.Problem(call.Target, call.Constrained);
        if (enumProblem != null)
            Warn("ARC033", enumProblem + " on " + _console + ", which does not keep enum names",
                "Use a switch or a table for the names.", call);
        string missing = _missingLibraries.Find(call.Target);
        if (missing != null)
            Warn("ARC034", missing + " does not work on " + _console,
                "See Console compatibility in the ArcLoader README.", call);
    }

    private void Warn(string code, string message, string help, ModCall call)
    {
        _diagnostics.Warning(code, message, help, _calls.Locate(call));
    }
}
