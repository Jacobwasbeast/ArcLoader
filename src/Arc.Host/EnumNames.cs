using System.Collections.Generic;
using Arc.Loader;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class EnumNames
{
    private const string EnumType = "System.Enum";
    private const string TextHandler = "System.Runtime.CompilerServices.DefaultInterpolatedStringHandler";
    private const string ToText = "ToString";
    private const byte GenericMethod = 0x0A;

    private static readonly HashSet<string> s_failing = new HashSet<string>
    {
        "Format", "GetName", "GetNames", "GetValues", "IsDefined", "Parse", "TryFormat", "TryParse"
    };

    private readonly ModEntry _mod;
    private readonly Module _module;
    private readonly Module _game;
    private readonly LaunchDiagnostics _diagnostics;

    public EnumNames(ModEntry mod, Module game, LaunchDiagnostics diagnostics)
    {
        _mod = mod;
        _module = new Module(Image.Read(mod.Manifest.Id, mod.Assembly));
        _game = game;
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

            if (instruction.Code is OpCodes.Call or OpCodes.Callvirt)
            {
                string problem = Problem(instruction.TokenValue, constrained);
                if (problem != null)
                    _diagnostics.Warning("ARC033", problem + " on Wii U, which does not keep enum names",
                        "Use a switch or a table for the names.",
                        ModSymbols.Locate(_mod, method, instruction.Offset) ?? _module.MethodKey(method));
            }

            constrained = 0;
        }
    }

    private string Problem(uint token, uint constrained)
    {
        SigType[] arguments = null;
        if (Token.Table(token) == TableId.MethodSpec)
        {
            uint[] spec = _module.Image.Row(token);
            arguments = ArgumentsOf(spec[1]);
            token = spec[0];
        }

        if (Token.Table(token) != TableId.MemberRef)
            return null;
        uint[] member = _module.Image.Row(token);
        if (Token.Table(member[0]) != TableId.TypeRef)
            return null;
        string type = _module.TypeName(member[0]);
        string name = _module.Image.String(member[1]);
        if (type == EnumType && s_failing.Contains(name))
            return "Enum." + name + " does not work";
        if (name == ToText && constrained != 0 && IsEnum(constrained))
            return _module.TypeName(constrained) + " becomes a number in text";
        if (type == TextHandler && arguments != null && arguments[0].Kind == SigKind.ValueType && IsEnum(arguments[0].Token))
            return _module.TypeName(arguments[0].Token) + " becomes a number in text";
        return null;
    }

    private SigType[] ArgumentsOf(uint blob)
    {
        BlobReader reader = _module.Image.Blob(blob);
        if (reader.Byte() != GenericMethod)
            throw new MetadataException(_mod.Manifest.Id + ": bad generic method signature");
        var arguments = new SigType[reader.Compressed()];
        for (int i = 0; i < arguments.Length; ++i)
            arguments[i] = SigType.Read(ref reader);
        return arguments;
    }

    private bool IsEnum(uint token)
    {
        TableId table = Token.Table(token);
        if (table == TableId.TypeDef)
            return IsEnum(_module, _module.TypeOf(token));
        return table == TableId.TypeRef && IsEnum(_game, _game.FindType(_module.TypeName(token)));
    }

    private static bool IsEnum(Module module, TypeInfo type)
    {
        return type != null && !Token.IsNil(type.Extends) && module.TypeName(type.Extends) == EnumType;
    }
}
