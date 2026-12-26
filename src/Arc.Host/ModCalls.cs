using System;
using System.Collections.Generic;
using Arc.Loader;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class ModCalls
{
    private readonly ModEntry _mod;

    public ModCalls(ModEntry mod)
    {
        _mod = mod;
        Module = new Module(Image.Read(mod.Manifest.Id, mod.Assembly));
    }

    public Module Module { get; }

    public void Visit(Action<ModCall> visitor)
    {
        uint methods = (uint)Module.Image.RowCount(TableId.MethodDef);
        for (uint row = 1; row <= methods; ++row)
        {
            uint body = Module.Image.Row(TableId.MethodDef, row)[0];
            if (body != 0)
                Visit(row, MethodBody.Read(Module.Image, body).Code, visitor);
        }
    }

    private static void Visit(uint method, List<Instr> code, Action<ModCall> visitor)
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
                visitor(new ModCall(method, instruction.Offset, instruction.TokenValue, constrained));
            constrained = 0;
        }
    }

    public bool TryGetExternal(uint token, out string type, out string method)
    {
        type = method = null;
        if (Token.Table(token) == TableId.MethodSpec)
            token = Module.Image.Row(token)[0];
        if (Token.Table(token) != TableId.MemberRef)
            return false;
        uint owner = Module.Image.Row(token)[0];
        if (Token.Table(owner) is not (TableId.TypeRef or TableId.TypeSpec))
            return false;
        type = Module.TypeName(owner);
        method = Module.Image.String(Module.Image.Row(token)[1]);
        return true;
    }

    public string Locate(ModCall call)
    {
        return ModSymbols.Locate(_mod, call.Method, call.Offset) ?? Module.MethodKey(call.Method);
    }
}
