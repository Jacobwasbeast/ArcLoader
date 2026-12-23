using System.Collections.Generic;

namespace Arc;

public sealed class ModMetadata
{
    private List<string> _provides;
    private readonly List<Person> _authors;
    private readonly List<ModDependency> _dependencies;

    internal ModMetadata(string id, string name, string version, string description, List<Person> authors, string icon,
        List<ModDependency> dependencies)
    {
        IconPath = string.IsNullOrEmpty(icon) ? null : icon;
        _dependencies = dependencies;
        Id = id;
        Name = name ?? id;
        Version = new Version(version);
        Description = description ?? "";
        _authors = authors;
    }

    public string Id { get; }
    public Version Version { get; }
    public string Name { get; }
    public string Description { get; }
    public string IconPath { get; }
    public List<Person> Authors => _authors.GetRange(0, _authors.Count);
    public List<ModDependency> Dependencies => _dependencies.GetRange(0, _dependencies.Count);
    public List<string> Provides => _provides == null ? new List<string>() : _provides.GetRange(0, _provides.Count);

    internal void Provide(string alias)
    {
        _provides ??= new List<string>();
        _provides.Add(alias);
    }

    internal bool Matches(string id)
    {
        return Id == id || (_provides != null && _provides.Contains(id));
    }
}
