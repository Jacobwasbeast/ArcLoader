using System;
using System.Collections.Generic;
using System.IO;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class SideReferences
{
    private readonly string _absent;
    private readonly LaunchDiagnostics _diagnostics;
    private readonly SideModules _modules;
    private readonly SideSignatures _signatures;
    private readonly HashSet<(string Assembly, uint Method, bool Conditional)> _seen = new();

    private sealed record Step(Module Module, uint Method, bool Conditional, Step Parent)
    {
        public string Path()
        {
            var calls = new Stack<string>();
            for (Step step = this; step != null; step = step.Parent)
            {
                string caller = step.Module.MethodKey(step.Method);
                if (step.Parent == null || step.Parent.Module.AssemblyName != step.Module.AssemblyName)
                    caller = step.Module.AssemblyName + ".dll " + caller;
                calls.Push(caller);
            }
            return string.Join(" via ", calls);
        }
    }

    public SideReferences(string absent, LaunchDiagnostics diagnostics, IEnumerable<ModAssembly> assemblies, GameContext context)
    {
        _absent = absent;
        _diagnostics = diagnostics;
        _modules = new SideModules(absent, assemblies, context);
        _signatures = new SideSignatures(absent);
    }

    public bool ValidateEntrypoint(string id, Type type, Type contract)
    {
        Module module = _modules.Find(type.Assembly.GetName().Name);
        if (module == null)
            return true;
        if (!Validate(id, module, Token.Row((uint)type.GetConstructor(Type.EmptyTypes).MetadataToken)))
            return false;
        if (contract == null)
            return true;
        foreach (var method in type.GetInterfaceMap(contract).TargetMethods)
        {
            Module owner = _modules.Find(method.Module.Assembly.GetName().Name);
            if (owner != null && !Validate(id, owner, Token.Row((uint)method.MetadataToken)))
                return false;
        }
        return true;
    }

    public bool Validate(string id, Module source, uint root)
    {
        if (!_modules.RequiresCheck(source.AssemblyName))
            return true;
        var pending = new Queue<Step>();
        pending.Enqueue(new Step(source, root, false, null));
        while (pending.TryDequeue(out Step next))
        {
            Module module = next.Module;
            if (!_seen.Add((module.AssemblyName, next.Method, next.Conditional)))
                continue;
            if (next.Parent == null || next.Parent.Module.AssemblyName != module.AssemblyName)
                EnqueueInitializer(pending, next, module, module.FindType("<Module>"), next.Conditional);
            if (next.Parent == null)
            {
                TypeInfo declaring = module.Types[(int)module.MethodOwner(next.Method) - 1];
                if (RequiresInitialization(declaring))
                    EnqueueInitializer(pending, next, module, declaring, next.Conditional);
            }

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
                string missing = _signatures.MissingType(module, token);
                if (missing == null)
                {
                    try
                    {
                        Follow(pending, next, instruction, conditional);
                        continue;
                    }
                    catch (Exception error) when (error is MissingMemberException or TypeLoadException or IOException or ArgumentException)
                    {
                        _diagnostics.Error("ARC017", next.Path() + ": " + error.GetBaseException().Message,
                            "Check the referenced helper and game assemblies.", id);
                        return false;
                    }
                }

                bool server = ArcLoader.Instance.EnvironmentType == EnvType.Server;
                string target = server ? "dedicated server" : "client";
                string other = server ? "client" : "server";
                string message = next.Path() + " references " + missing + " from " + _absent +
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

    private void Follow(Queue<Step> pending, Step next, Instr instruction, bool conditional)
    {
        bool deferred = instruction.Code is OpCodes.Ldftn or OpCodes.Ldvirtftn;
        bool field = instruction.Code is OpCodes.Ldsfld or OpCodes.Ldsflda or OpCodes.Stsfld;
        if (!deferred && !field && instruction.Code is not (OpCodes.Call or OpCodes.Callvirt or OpCodes.Newobj))
            return;

        uint token = instruction.TokenValue;
        if (Token.Table(token) == TableId.MethodSpec)
            token = next.Module.Image.Row(token)[0];
        if (!_modules.Resolve(next.Module, next.Method, token, out Module target, out uint member))
            return;

        uint row = Token.Row(member);
        uint owner;
        if (field)
            owner = target.FieldOwner(row);
        else
        {
            if (Token.Table(member) != TableId.MethodDef)
                return;
            pending.Enqueue(new Step(target, row, conditional || deferred, next));
            if (deferred || (instruction.Code != OpCodes.Newobj && ((System.Reflection.MethodAttributes)target.MethodFlags(row) & System.Reflection.MethodAttributes.Static) == 0))
                return;
            owner = target.MethodOwner(row);
        }

        TypeInfo type = target.Types[(int)owner - 1];
        if (field || RequiresInitialization(type))
            EnqueueInitializer(pending, next, target, type, conditional);
    }

    private static bool RequiresInitialization(TypeInfo type)
    {
        return ((System.Reflection.TypeAttributes)type.Flags & System.Reflection.TypeAttributes.BeforeFieldInit) == 0;
    }

    private static void EnqueueInitializer(Queue<Step> pending, Step caller, Module module, TypeInfo type, bool conditional)
    {
        if (type == null)
            return;
        for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
            if (module.MethodName(row) == ".cctor")
            {
                pending.Enqueue(new Step(module, row, conditional, caller));
                break;
            }
    }
}
