using System;
using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Host;

internal sealed class SideModules
{
    private readonly GameContext _context;
    private readonly Dictionary<string, ModAssembly> _affected = new(StringComparer.OrdinalIgnoreCase);

    public SideModules(string absent, IEnumerable<ModAssembly> assemblies, GameContext context)
    {
        _context = context;
        var callers = new Dictionary<string, List<ModAssembly>>(StringComparer.OrdinalIgnoreCase);
        foreach (ModAssembly assembly in assemblies)
        {
            foreach (var reference in assembly.References)
            {
                if (!callers.TryGetValue(reference.Name, out List<ModAssembly> list))
                    callers[reference.Name] = list = new List<ModAssembly>();
                list.Add(assembly);
            }
        }

        var pending = new Queue<string>();
        pending.Enqueue(absent);
        while (pending.TryDequeue(out string name))
        {
            if (!callers.TryGetValue(name, out List<ModAssembly> list))
                continue;
            foreach (ModAssembly caller in list)
                if (_affected.TryAdd(caller.Identity.Name, caller))
                    pending.Enqueue(caller.Identity.Name);
        }
    }

    public bool RequiresCheck(string assembly)
    {
        return _affected.ContainsKey(assembly);
    }

    public Module Find(string assembly)
    {
        return _affected.TryGetValue(assembly, out ModAssembly match) ? match.Metadata : null;
    }

    public bool Resolve(Module source, uint caller, uint token, out Module target, out uint definition)
    {
        target = source;
        definition = token;
        if (Token.Table(token) != TableId.MemberRef)
            return true;

        uint parent = source.Image.Row(token)[0];
        bool constructed = Token.Table(parent) == TableId.TypeSpec;
        if (constructed)
        {
            var reader = source.Image.Blob(source.Image.Row(parent)[0]);
            SigType type = SigType.Read(ref reader);
            if (type.Kind != SigKind.GenericInst)
                return false;
            parent = type.Inner.Token;
        }
        if (Token.Table(parent) is not (TableId.TypeRef or TableId.TypeDef) ||
            !_affected.ContainsKey(source.ScopeOf(parent)))
            return false;

        var assembly = _context.LoadFromAssemblyName(_affected[source.AssemblyName].Identity);
        var module = assembly.ManifestModule;
        var method = constructed ? module.ResolveMethod((int)Token.Make(TableId.MethodDef, caller)) : null;
        var member = module.ResolveMember((int)token, method?.DeclaringType?.GetGenericArguments(),
            method?.IsGenericMethod == true ? method.GetGenericArguments() : null);
        target = Find(member.Module.Assembly.GetName().Name);
        definition = (uint)member.MetadataToken;
        return target != null;
    }
}
