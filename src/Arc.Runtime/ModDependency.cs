using System.Collections.Generic;
using System.Text;

namespace Arc;

public sealed class ModDependency
{
    public ModDependency(string modId, string range, DependencyKind kind)
    {
        ModId = modId;
        Range = range;
        Kind = kind;
    }

    public string ModId { get; }
    public string Range { get; }
    public DependencyKind Kind { get; }

    public string getModId() => ModId;

    public string getVersionRange() => Range;

    public bool isOptional() => Kind != DependencyKind.Required;

    public static string Encode(List<ModDependency> dependencies)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < dependencies.Count; ++i)
        {
            ModDependency dependency = dependencies[i];
            if (i != 0)
                text.Append('\n');
            text.Append(dependency.ModId).Append('\t').Append(dependency.Range).Append('\t')
                .Append((char)dependency.Kind);
        }

        return text.ToString();
    }

    internal static List<ModDependency> Decode(string text)
    {
        List<ModDependency> dependencies = new List<ModDependency>();
        if (string.IsNullOrEmpty(text))
            return dependencies;

        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; ++i)
        {
            string[] parts = lines[i].Split('\t');
            if (parts.Length != 3 || parts[0].Length == 0 || parts[2].Length != 1)
                throw new System.InvalidOperationException("Invalid dependency record " + lines[i]);
            dependencies.Add(new ModDependency(parts[0], parts[1], (DependencyKind)parts[2][0]));
        }

        return dependencies;
    }
}
