using System.Collections.Generic;
using Arc.Loader;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class ConsoleCalls
{
    private readonly ModEntry _mod;
    private readonly Module _module;
    private readonly EnumNames _enumNames;
    private readonly MissingLibraries _missingLibraries;
    private readonly string _console;
    private readonly LaunchDiagnostics _diagnostics;

    public ConsoleCalls(ModEntry mod, Module game, string console, LaunchDiagnostics diagnostics)
    {
        _mod = mod;
        _module = new Module(Image.Read(mod.Manifest.Id, mod.Assembly));
        _enumNames = new EnumNames(_module, game);
        _missingLibraries = new MissingLibraries(_module);
        _console = console;
        _diagnostics = diagnostics;
    }

    public void Report()
    {
        uint methods = (uint)_module.Image.RowCount(TableId.MethodDef);
        for (uint row = 1; row <= methods; ++row)
        {
            uint body = _module.Image.Row(TableId.MethodDef, row)[0];
            if (body != 0)
                Report(row, MethodBody.Read(_module.Image, body).Code);
        }
    }

    private void Report(uint method, List<Instr> code)
    {
        uint constrained = 0;
        foreach (Instr instruction in code)
        {
            if (instruction.Code == OpCodes.Constrained)
            {
                constrained = instruction.TokenValue;
                continue;
            }

            if (instruction.Code is OpCodes.Call or OpCodes.Callvirt or OpCodes.Newobj)
                ReportCall(method, instruction, constrained);
            constrained = 0;
        }
    }

    private void ReportCall(uint method, Instr instruction, uint constrained)
    {
        string enumProblem = _enumNames.Problem(instruction.TokenValue, constrained);
        if (enumProblem != null)
            Warn("ARC033", enumProblem + " on " + _console + ", which does not keep enum names",
                "Use a switch or a table for the names.", method, instruction);
        string missing = _missingLibraries.Find(instruction.TokenValue);
        if (missing != null)
            Warn("ARC034", missing + " does not work on " + _console,
                "See Console compatibility in the ArcLoader README.", method, instruction);
    }

    private void Warn(string code, string message, string help, uint method, Instr instruction)
    {
        _diagnostics.Warning(code, message, help,
            ModSymbols.Locate(_mod, method, instruction.Offset) ?? _module.MethodKey(method));
    }
}
