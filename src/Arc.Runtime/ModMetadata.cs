using System.Collections.Generic;

namespace Arc;

public sealed class ModMetadata
{
    private List<string> _provides;
    private Dictionary<string, string> _contact;
    private List<Person> _contributors = new List<Person>();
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
    public string OlderGameVersion { get; internal set; }
    public string License { get; private set; } = "";
    public string CustomJson { get; private set; } = "{}";
    public List<Person> Authors => _authors.GetRange(0, _authors.Count);
    public List<Person> Contributors => _contributors.GetRange(0, _contributors.Count);
    public List<ModDependency> Dependencies => _dependencies.GetRange(0, _dependencies.Count);
    public List<string> Provides => _provides == null ? new List<string>() : _provides.GetRange(0, _provides.Count);

    public Dictionary<string, string> Contact =>
        _contact == null ? new Dictionary<string, string>() : new Dictionary<string, string>(_contact);

    internal void SetDetails(List<Person> contributors, string license, string contact, string custom)
    {
        _contributors = contributors;
        License = license ?? "";
        if (!string.IsNullOrEmpty(custom))
            CustomJson = custom;
        if (string.IsNullOrEmpty(contact))
            return;
        _contact = new Dictionary<string, string>();
        string[] lines = contact.Split('\n');
        for (int i = 0; i < lines.Length; ++i)
        {
            int tab = lines[i].IndexOf('\t');
            _contact[lines[i].Substring(0, tab)] = lines[i].Substring(tab + 1);
        }
    }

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
