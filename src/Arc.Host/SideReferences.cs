using System;
using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class SideReferences
{
    private const byte GenericMethodInstantiation = 0x0A;
    private readonly string _absent;
    private readonly LaunchDiagnostics _diagnostics;
    private readonly HashSet<(Module, uint, bool)> _seen = new();

    public SideReferences(string absent, LaunchDiagnostics diagnostics)
    {
        _absent = absent;
        _diagnostics = diagnostics;
    }

    public bool ValidateEntrypoint(string id, Module module, Type type, Type contract)
    {
        if (type.TypeInitializer != null &&
            !Validate(id, module, Token.Row((uint)type.TypeInitializer.MetadataToken)))
            return false;
        if (!Validate(id, module, Token.Row((uint)type.GetConstructor(Type.EmptyTypes).MetadataToken)))
            return false;
        if (contract == null)
            return true;
        foreach (var method in type.GetInterfaceMap(contract).TargetMethods)
            if (method.Module == type.Module && !Validate(id, module, Token.Row((uint)method.MetadataToken)))
                return false;
        return true;
    }

    public bool Validate(string id, Module module, uint root)
    {
        var pending = new Queue<(uint Method, bool Conditional)>();
        pending.Enqueue((root, false));
        while (pending.TryDequeue(out var next))
        {
            if (!_seen.Add((module, next.Method, next.Conditional)))
                continue;
            uint rva = module.Image.Row(TableId.MethodDef, next.Method)[0];
            if (rva == 0)
                continue;
            MethodBody body = MethodBody.Read(module.Image, rva);
            bool conditional = next.Conditional || body.Clauses.Count != 0;
            foreach (Instr instruction in body.Code)
            {
                if (OpCodes.IsBranch(instruction.Code) || instruction.Code == OpCodes.Switch ||
                    OpCodes.EndsBlock(instruction.Code))
                    conditional = true;
                if (OpCodes.OperandOf(instruction.Code) != Operand.Token)
                    continue;

                uint token = instruction.TokenValue;
                string missing = MissingType(module, token);
                if (Token.Table(token) == TableId.MethodSpec)
                    token = module.Image.Row(token)[0];
                if (Token.Table(token) == TableId.MethodDef)
                {
                    bool deferred = instruction.Code is OpCodes.Ldftn or OpCodes.Ldvirtftn;
                    if (deferred || instruction.Code is OpCodes.Call or OpCodes.Callvirt or OpCodes.Newobj)
                        pending.Enqueue((Token.Row(token), conditional || deferred));
                }
                if (missing == null)
                    continue;

                string caller = module.MethodKey(root);
                if (next.Method != root)
                    caller += " via " + module.MethodKey(next.Method);
                bool server = ArcLoader.Instance.EnvironmentType == EnvType.Server;
                string target = server ? "dedicated server" : "client";
                string other = server ? "client" : "server";
                string message = caller + " references " + missing + " from " + _absent +
                                 ", which is unavailable on the " + target + ".";
                string remedy = "Move the reference to a " + other + " entrypoint or hook.";
                if (!conditional)
                {
                    _diagnostics.Error("ARC020", message, remedy, id);
                    return false;
                }

                _diagnostics.Warning("ARC021", "Check whether this path can run on this side. " + message, remedy, id);
                break;
            }
        }

        return true;
    }

    private string MissingType(Module module, uint token)
    {
        if (Token.Table(token) == TableId.MethodSpec)
        {
            uint[] method = module.Image.Row(token);
            BlobReader args = module.Image.Blob(method[1]);
            if (args.Byte() != GenericMethodInstantiation)
                throw new MetadataException("Invalid generic method signature");
            uint count = args.Compressed();
            for (uint i = 0; i < count; ++i)
            {
                string missing = MissingType(module, SigType.Read(ref args));
                if (missing != null)
                    return missing;
            }

            token = method[0];
        }

        if (Token.Table(token) == TableId.MemberRef)
            token = module.Image.Row(token)[0];
        if (Token.Table(token) == TableId.TypeRef && module.ScopeOf(token) == _absent)
            return module.TypeName(token);
        if (Token.Table(token) != TableId.TypeSpec)
            return null;
        BlobReader signature = module.Image.Blob(module.Image.Row(token)[0]);
        return MissingType(module, SigType.Read(ref signature));
    }

    private string MissingType(Module module, SigType type)
    {
        if (type.Kind is SigKind.Class or SigKind.ValueType)
            return MissingType(module, type.Token);
        string missing = type.Inner == null ? null : MissingType(module, type.Inner);
        if (missing == null && type.Args != null)
            foreach (SigType arg in type.Args)
            {
                missing = MissingType(module, arg);
                if (missing != null)
                    break;
            }

        return missing;
    }
}
