using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

internal static class InjectionReader
{
    private static string CleanTypeName(string name)
    {
        int comma = name.IndexOf(',');
        if (comma >= 0)
            name = name.Substring(0, comma);
        return name.Trim().Replace('+', '/');
    }

    private static string AssemblyOfTypeName(string name)
    {
        int comma = name.IndexOf(',');
        if (comma < 0)
            return null;
        int end = name.IndexOf(',', comma + 1);
        string assembly = (end < 0 ? name.Substring(comma + 1) : name.Substring(comma + 1, end - comma - 1)).Trim();
        return assembly.Length == 0 ? null : assembly;
    }

    public static void Collect(ModSource mod, List<Injection> injections, List<string> errors)
    {
        Module m = mod.Module;
        for (int i = 0; i < m.Types.Count; ++i)
        {
            TypeInfo type = m.Types[i];
            List<CustomAttr> attrs = m.AttributesOf(type.Token);
            string target = null;
            string targetAssembly = null;
            int priority = 1000;
            List<string> whenUsed = null;
            for (int a = 0; a < attrs.Count; ++a)
            {
                string attrName = m.AttributeTypeName(attrs[a]);
                if (attrName == "Arc.WhenUsedAttribute")
                {
                    whenUsed ??= new List<string>();
                    AttributeArgs usage = AttributeArgs.Read(m, attrs[a]);
                    string selector = (string)usage.Fixed[0];
                    if (usage.Fixed.Count == 2)
                        selector = CleanTypeName(selector) + "::" + ((string)usage.Fixed[1] ?? "*");
                    whenUsed.Add(selector);
                    continue;
                }

                if (attrName != "Arc.MixinAttribute")
                    continue;
                AttributeArgs args = AttributeArgs.Read(m, attrs[a]);
                string written = (string)args.Fixed[0];
                target = CleanTypeName(written);
                targetAssembly = AssemblyOfTypeName(written);
                if (args.Named.TryGetValue("Priority", out object p))
                    priority = (int)p;
            }

            if (target == null)
                continue;
            if ((type.Flags & 7) != 1 && (type.Flags & 7) != 2)
            {
                errors.Add(mod.Id + ": mixin class " + type.FullName + " must be public");
                continue;
            }

            Dictionary<string, HookGroup> groups = null;
            for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
            {
                int first = injections.Count;
                HookGroup group = null;
                List<CustomAttr> mattrs = m.AttributesOf(Token.Make(TableId.MethodDef, row));
                for (int a = 0; a < mattrs.Count; ++a)
                {
                    string name = m.AttributeTypeName(mattrs[a]);
                    if (name == "Arc.InjectionGroupAttribute")
                    {
                        group = HookGroup.Read(ref groups, mod.Id + ": " + type.FullName, AttributeArgs.Read(m, mattrs[a]), errors);
                        continue;
                    }

                    Injection inj = null;
                    if (name == "Arc.InjectAttribute")
                    {
                        AttributeArgs args = AttributeArgs.Read(m, mattrs[a]);
                        inj = new Injection
                        {
                            Kind = InjectionKind.Inject,
                            Method = (string)args.Fixed[0],
                            At = (At)(int)args.Fixed[1]
                        };
                        if (args.Named.TryGetValue("Target", out object t))
                            inj.Target = (string)t;
                        ReadMatches(inj, args);
                        inj.After = args.Named.TryGetValue("After", out object af) && (bool)af;
                    }
                    else if (name == "Arc.RedirectAttribute")
                    {
                        AttributeArgs args = AttributeArgs.Read(m, mattrs[a]);
                        inj = new Injection
                        {
                            Kind = InjectionKind.Redirect,
                            Method = (string)args.Fixed[0],
                            Target = (string)args.Fixed[1]
                        };
                        ReadMatches(inj, args);
                    }
                    else if (name == "Arc.OverwriteAttribute")
                    {
                        AttributeArgs args = AttributeArgs.Read(m, mattrs[a]);
                        inj = new Injection { Kind = InjectionKind.Overwrite, Method = (string)args.Fixed[0] };
                    }

                    if (inj == null)
                        continue;
                    inj.Mod = mod;
                    inj.Handler = row;
                    inj.Priority = priority;
                    inj.TargetType = target;
                    inj.TargetAssembly = targetAssembly;
                    inj.WhenUsed = whenUsed;
                    injections.Add(inj);
                }

                if (group == null)
                    continue;
                if (first == injections.Count)
                    errors.Add(mod.Id + ": " + m.MethodKey(row) + ": an injection group requires Inject or Redirect");
                for (int j = first; j < injections.Count; ++j)
                {
                    if (injections[j].Kind == InjectionKind.Overwrite)
                        errors.Add(injections[j].Where + ": overwrites cannot belong to an injection group");
                    injections[j].Group = group;
                }
            }
        }
    }

    private static void ReadMatches(Injection injection, AttributeArgs args)
    {
        injection.Ordinal = args.Named.TryGetValue("Ordinal", out object ordinal) ? (int)ordinal : -1;
        if (args.Named.TryGetValue("MinMatches", out object minimum))
            injection.MinMatches = (int)minimum;
        if (args.Named.TryGetValue("MaxMatches", out object maximum))
            injection.MaxMatches = (int)maximum;
        if (args.Named.TryGetValue("ExpectedMatches", out object expected))
            injection.ExpectedMatches = (int)expected;
    }
}
