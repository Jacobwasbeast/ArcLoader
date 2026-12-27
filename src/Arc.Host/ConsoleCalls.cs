using Arc.Loader;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class ConsoleCalls
{
    private readonly ModCalls _calls;
    private readonly EnumNames _enumNames;
    private readonly MissingLibraries _missingLibraries;
    private readonly NumberBytes _numberBytes;
    private readonly ConsoleDevice _device;
    private readonly LaunchDiagnostics _diagnostics;

    public ConsoleCalls(ModEntry mod, Module game, ConsoleDevice device, LaunchDiagnostics diagnostics)
    {
        _calls = new ModCalls(mod);
        _enumNames = new EnumNames(_calls.Module, game);
        _missingLibraries = new MissingLibraries(_calls);
        _numberBytes = new NumberBytes(_calls);
        _device = device;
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
            Warn("ARC033", enumProblem + " on " + _device.Name + ", which does not keep enum names",
                "Use a switch or a table for the names.", call);
        string missing = _missingLibraries.Find(call.Target);
        if (missing != null)
            Warn("ARC034", missing + " does not work on " + _device.Name,
                "See Console compatibility in the ArcLoader README.", call);
        string reversed = _device.IsBigEndian ? _numberBytes.Find(call.Target) : null;
        if (reversed != null)
            Warn("ARC036", reversed + " gives the bytes of a number in reverse on " + _device.Name,
                "Use BinaryPrimitives for bytes that go into a file or a packet.", call);
    }

    private void Warn(string code, string message, string help, ModCall call)
    {
        _diagnostics.Warning(code, message, help, _calls.Locate(call));
    }
}
