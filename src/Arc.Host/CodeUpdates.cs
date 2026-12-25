using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Metadata;
using System.Text;
using Arc.Host;

[assembly: MetadataUpdateHandler(typeof(CodeUpdates))]

namespace Arc.Host;

internal static class CodeUpdates
{
    private static readonly Dictionary<string, string> s_hooks = new Dictionary<string, string>(StringComparer.Ordinal);
    private static Assembly s_mod;

    public static void Track(Assembly mod)
    {
        foreach (Type type in mod.GetTypes())
            if (IsMixin(type))
                s_hooks[type.FullName] = DescribeHooks(type);
        s_mod = mod;
    }

    internal static void UpdateApplication(Type[] types)
    {
        if (s_mod == null || types == null)
            return;
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Type type in types)
        {
            if (type.Assembly != s_mod)
                continue;
            Type outer = type;
            while (outer.DeclaringType != null)
                outer = outer.DeclaringType;
            names.Add(outer.Name);
            if (HooksChanged(type))
                GameRestart.Request("The hooks in " + type.Name + " changed");
        }

        if (names.Count != 0)
            Log.Info("arcloader", "Updated " + string.Join(", ", names));
    }

    private static bool HooksChanged(Type type)
    {
        s_hooks.TryGetValue(type.FullName, out string before);
        return before != (IsMixin(type) ? DescribeHooks(type) : null);
    }

    private static bool IsMixin(Type type) => type.IsDefined(typeof(MixinAttribute), false);

    private static string DescribeHooks(Type type)
    {
        const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public |
                                 BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var hooks = new SortedSet<string>(StringComparer.Ordinal) { DescribeAttributes(type.CustomAttributes) };
        foreach (MethodInfo method in type.GetMethods(all))
        {
            string attributes = DescribeAttributes(method.CustomAttributes);
            if (attributes.Length == 0)
                continue;
            var hook = new StringBuilder(attributes).Append(method);
            foreach (ParameterInfo parameter in method.GetParameters())
                hook.Append(DescribeAttributes(parameter.CustomAttributes)).Append(',');
            hooks.Add(hook.ToString());
        }

        return string.Join('\n', hooks);
    }

    private static string DescribeAttributes(IEnumerable<CustomAttributeData> attributes)
    {
        var text = new StringBuilder();
        foreach (CustomAttributeData attribute in attributes)
            if (attribute.AttributeType.Assembly == typeof(MixinAttribute).Assembly)
                text.Append(attribute);
        return text.ToString();
    }
}
