using System.Collections.Generic;
using System.Text;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class HookGroup
{
    private readonly string _scope;
    private int _minimum = 1;
    private int _maximum = int.MaxValue;

    private HookGroup(string scope, string name)
    {
        _scope = scope;
        Name = name;
    }

    public string Name { get; }

    public static HookGroup Read(ref Dictionary<string, HookGroup> groups, string scope, AttributeArgs args,
        List<string> errors)
    {
        string name = (string)args.Fixed[0];
        if (string.IsNullOrWhiteSpace(name))
        {
            errors.Add(scope + ": an injection group needs a name");
            return null;
        }

        groups ??= new Dictionary<string, HookGroup>();
        if (!groups.TryGetValue(name, out HookGroup group))
        {
            group = new HookGroup(scope, name);
            groups.Add(name, group);
        }

        int min = args.Named.TryGetValue("MinMatches", out object low) ? (int)low : 1;
        int max = args.Named.TryGetValue("MaxMatches", out object high) ? (int)high : int.MaxValue;
        group._minimum = System.Math.Max(group._minimum, min);
        group._maximum = System.Math.Min(group._maximum, max);
        if (min < 1 || group._maximum < group._minimum)
            errors.Add(scope + ": invalid or conflicting limits for injection group " + name);
        return group;
    }

    public static void Validate(List<Injection> injections, List<string> errors)
    {
        Dictionary<HookGroup, int> counts = null;
        foreach (Injection hook in injections)
        {
            if (hook.Group == null)
                continue;
            counts ??= new Dictionary<HookGroup, int>();
            counts.TryGetValue(hook.Group, out int count);
            counts[hook.Group] = count + hook.SelectedCount;
        }

        if (counts == null)
            return;
        foreach (KeyValuePair<HookGroup, int> pair in counts)
        {
            HookGroup group = pair.Key;
            if (pair.Value < group._minimum || pair.Value > group._maximum)
                errors.Add(group.Failure(pair.Value, injections));
        }
    }

    private string Failure(int count, List<Injection> injections)
    {
        var text = new StringBuilder(_scope);
        text.Append(": injection group ").Append(Name).Append(" selected ").Append(count);
        if (count < _minimum)
            text.Append(", minimum is ").Append(_minimum);
        else
            text.Append(", maximum is ").Append(_maximum);
        foreach (Injection hook in injections)
        {
            if (hook.Group != this)
                continue;
            text.Append(" [").Append(hook.Method).Append(" ").Append(hook.Location);
            if (hook.Ordinal >= 0)
                text.Append(" ordinal ").Append(hook.Ordinal);
            text.Append(" = ").Append(hook.SelectedCount).Append(']');
        }
        return text.ToString();
    }
}
