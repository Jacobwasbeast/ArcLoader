using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class BootstrapWriter
{
    private readonly Module _game;
    private readonly Importer _import;
    private readonly List<ModSource> _mods;
    private readonly List<BootEntry> _entries;
    private readonly string _gameDir;
    private readonly string _configDir;
    private readonly string _platform;

    public BootstrapWriter(Module game, Importer importer, List<ModSource> mods, List<BootEntry> entries,
        string gameDir, string configDir, string platform)
    {
        _game = game;
        _import = importer;
        _mods = mods;
        _entries = entries;
        _gameDir = gameDir;
        _configDir = configDir;
        _platform = platform;
    }

    public void Write(List<uint> changed)
    {
        TypeInfo loader = _game.FindType("Arc.ModLoader");
        if (loader == null)
            throw new WeaveException("Arc.ModLoader is not part of " + _game.AssemblyName);
        uint boot = 0;
        uint bootEntrypoints = 0;
        uint provide = 0;
        uint register = 0;
        uint addEntrypoint = 0;
        uint setPaths = 0;
        uint constructing = 0;
        uint setPlatform = 0;
        uint setDetails = 0;
        uint setOlderGame = 0;
        for (uint row = loader.MethodStart; row < loader.MethodEnd; ++row)
        {
            string name = _game.MethodName(row);
            int count = _game.MethodSignature(row).Params.Length;
            if (name == "Bootstrap" && count == 0)
                boot = row;
            else if (name == "BootstrapEntrypoints" && count == 0)
                bootEntrypoints = row;
            else if (name == "Register" && count == 8)
                register = row;
            else if (name == "Provide" && count == 2)
                provide = row;
            else if (name == "AddEntrypoint" && count == 3)
                addEntrypoint = row;
            else if (name == "ConstructingEntrypoint" && count == 3)
                constructing = row;
            else if (name == "SetPaths" && count == 2)
                setPaths = row;
            else if (name == "SetPlatform" && count == 1)
                setPlatform = row;
            else if (name == "SetDetails" && count == 6)
                setDetails = row;
            else if (name == "SetOlderGame" && count == 2)
                setOlderGame = row;
        }

        if (boot == 0 || bootEntrypoints == 0 || register == 0 || addEntrypoint == 0 || setPaths == 0)
            throw new WeaveException(
                "Arc.ModLoader is missing Bootstrap(), BootstrapEntrypoints(), Register(), AddEntrypoint() or SetPaths()");
        MethodBody body = new MethodBody { MaxStack = 8, InitLocals = false };
        MethodBody entries = new MethodBody { MaxStack = 3, InitLocals = false };
        if (_gameDir != null || _configDir != null)
        {
            body.Code.Add(Text(_gameDir ?? ""));
            body.Code.Add(Text(_configDir ?? ""));
            body.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, setPaths)));
        }

        if (_platform != null && setPlatform != 0)
        {
            body.Code.Add(Text(_platform));
            body.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, setPlatform)));
        }

        for (int i = 0; i < _entries.Count; ++i)
        {
            BootEntry e = _entries[i];
            body.Code.Add(Text(e.Id));
            body.Code.Add(Text(e.Name));
            body.Code.Add(Text(e.Version));
            body.Code.Add(Text(e.Description));
            body.Code.Add(Text(e.Folder));
            body.Code.Add(Text(e.Authors ?? ""));
            body.Code.Add(Text(e.Icon ?? ""));
            body.Code.Add(Text(e.Depends ?? ""));
            body.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, register)));
            if (setDetails != 0 && HasDetails(e))
            {
                body.Code.Add(Text(e.Id));
                body.Code.Add(Text(e.Contributors ?? ""));
                body.Code.Add(Text(e.Parent ?? ""));
                body.Code.Add(Text(e.License ?? ""));
                body.Code.Add(Text(e.Contact ?? ""));
                body.Code.Add(Text(e.Custom ?? ""));
                body.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, setDetails)));
            }

            if (setOlderGame != 0 && e.OlderGameVersion != null)
            {
                body.Code.Add(Text(e.Id));
                body.Code.Add(Text(e.OlderGameVersion));
                body.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, setOlderGame)));
            }

            if (provide == 0 && e.Provides.Count != 0)
                throw new WeaveException(e.Id + " provides additional IDs and needs an ArcLoader 0.6 or newer target");
            for (int p = 0; p < e.Provides.Count; ++p)
            {
                body.Code.Add(Text(e.Id));
                body.Code.Add(Text(e.Provides[p]));
                body.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, provide)));
            }

            for (int p = 0; p < e.Entrypoints.Count; ++p)
            {
                if (constructing != 0)
                {
                    entries.Code.Add(Text(e.Id));
                    entries.Code.Add(Text(e.Entrypoints[p].Key));
                    entries.Code.Add(Text(e.Entrypoints[p].Value));
                    entries.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, constructing)));
                }

                entries.Code.Add(Text(e.Id));
                entries.Code.Add(Text(e.Entrypoints[p].Key));
                entries.Code.Add(Instr.Tok(OpCodes.Newobj, EntryCtor(e, e.Entrypoints[p].Key, e.Entrypoints[p].Value)));
                entries.Code.Add(Instr.Tok(OpCodes.Call, Token.Make(TableId.MethodDef, addEntrypoint)));
            }
        }

        body.Code.Add(Instr.Op(OpCodes.Ret));
        entries.Code.Add(Instr.Op(OpCodes.Ret));
        _game.Image.SetBody(boot, body.Encode());
        _game.Image.SetBody(bootEntrypoints, entries.Encode());
        changed.Add(boot);
        changed.Add(bootEntrypoints);
    }

    private static bool HasDetails(BootEntry e)
    {
        return !string.IsNullOrEmpty(e.Contributors) || e.Parent != null || e.License != null || e.Contact != null ||
               e.Custom != null;
    }

    private Instr Text(string s)
    {
        if (s == null)
            return Instr.Op(OpCodes.Ldnull);
        return Instr.Tok(OpCodes.Ldstr, _game.Image.AddUserString(s));
    }

    private static string EntrypointInterface(string key)
    {
        if (key == "main")
            return "Arc.IModInitializer";
        if (key == "client")
            return "Arc.IClientModInitializer";
        if (key == "server")
            return "Arc.IDedicatedServerModInitializer";
        return null;
    }

    private static bool Implements(Module m, TypeInfo type, string iface)
    {
        for (int depth = 0; type != null && depth < 64; ++depth)
        {
            int n = m.Image.RowCount(TableId.InterfaceImpl);
            for (uint i = 1; i <= n; ++i)
            {
                uint[] r = m.Image.Row(TableId.InterfaceImpl, i);
                if (Token.Row(r[0]) == type.Row && m.TypeName(r[1]) == iface)
                    return true;
            }

            if (Token.IsNil(type.Extends) || Token.Table(type.Extends) != TableId.TypeDef)
                return false;
            type = m.TypeOf(type.Extends);
        }

        return false;
    }

    private uint EntryCtor(BootEntry e, string key, string typeName)
    {
        Module m = null;
        for (int i = 0; i < _mods.Count; ++i)
            if (_mods[i].Module.Image == e.Assembly)
                m = _mods[i].Module;
        if (m == null)
            m = new Module(e.Assembly);
        TypeInfo type = m.FindType(typeName);
        if (type == null || type.IsAbstract)
            throw new WeaveException(e.Id + ": " + key + " entrypoint " + typeName +
                                     " is not a concrete class in its assembly");
        string iface = EntrypointInterface(key);
        if (iface != null && !Implements(m, type, iface))
            throw new WeaveException(e.Id + ": " + key + " entrypoint " + typeName + " does not implement " + iface);
        for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
            if (m.MethodName(row) == ".ctor" && m.MethodSignature(row).Params.Length == 0 &&
                (m.MethodFlags(row) & 7) == 6)
                return _import.ImportMethod(m, row);
        throw new WeaveException(e.Id + ": " + key + " entrypoint " + typeName +
                                 " has no public parameterless constructor");
    }
}
