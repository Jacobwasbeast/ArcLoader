using System.Collections.Generic;

namespace Arc.Loader;

public sealed class Manifest
{
    public string Id { get; init; }
    public string Name { get; init; }
    public string Version { get; init; }
    public string Description { get; init; }
    public string Assembly { get; init; }
    public string Icon { get; init; }
    public string Environment { get; init; } = "*";
    public string License { get; init; }
    public string Custom { get; init; }
    public List<Person> Authors { get; } = new List<Person>();
    public List<Person> Contributors { get; } = new List<Person>();
    public List<KeyValuePair<string, string>> Contact { get; } = new List<KeyValuePair<string, string>>();
    public List<KeyValuePair<string, string>> Entrypoints { get; } = new List<KeyValuePair<string, string>>();
    public List<ModDependency> Depends { get; } = new List<ModDependency>();
    public List<string> Provides { get; } = new List<string>();
    public List<string> Platforms { get; } = new List<string>();
    public List<string> GameBuilds { get; } = new List<string>();

    public static Manifest Parse(string text, string where)
    {
        object root;
        try
        {
            root = Json.Parse(text);
        }
        catch (JsonException e)
        {
            throw new LoadException(where + ": " + e.Message);
        }

        if (!(root is Dictionary<string, object> obj))
            throw new LoadException(where + ": the manifest must be a JSON object");
        Text(obj, "$schema", where, false);
        if (Take(obj, "custom", where, out object custom) && !(custom is Dictionary<string, object>))
            throw new LoadException(where + ": custom must be an object");
        string id = Text(obj, "id", where, true);
        Manifest m = new Manifest
        {
            Id = id,
            Name = Text(obj, "name", where, false) ?? id,
            Version = Text(obj, "version", where, true),
            Description = Text(obj, "description", where, false) ?? "",
            Assembly = Text(obj, "assembly", where, false),
            Icon = Text(obj, "icon", where, false),
            Environment = Text(obj, "environment", where, false) ?? "*",
            License = Text(obj, "license", where, false),
            Custom = custom == null ? null : Json.Write(custom)
        };
        if (m.Assembly != null && !ValidPath(m.Assembly, ".dll"))
            throw new LoadException(where + ": assembly must be a .dll path inside the mod folder");
        if (m.Icon != null && !ValidPath(m.Icon, ".png"))
            throw new LoadException(where + ": icon \"" + m.Icon + "\" must be a .png path inside the mod folder");
        if (Take(obj, "schemaVersion", where, out object schema) && !(schema is double d && d == 1.0))
            throw new LoadException(where + ": schemaVersion must be 1");
        if (m.Environment != "*" && m.Environment != "client" && m.Environment != "server")
            throw new LoadException(where + ": environment must be \"*\", \"client\" or \"server\"");
        ReadPeople(obj, "authors", where, m.Authors);
        ReadPeople(obj, "contributors", where, m.Contributors);
        AddContact(m, obj, where);
        AddEntrypoints(m, obj, where);
        if (!ValidId(m.Id))
            throw new LoadException(where + ": id \"" + m.Id + "\" must be lower case letters, digits, '-' or '_'");
        if (!SemVer.TryParse(m.Version, out _))
            throw new LoadException(where + ": version \"" + m.Version + "\" is not a version like 1.2.0");
        AddDeps(m, obj, "depends", DependencyKind.Required, where);
        AddDeps(m, obj, "suggests", DependencyKind.Suggested, where);
        AddDeps(m, obj, "recommends", DependencyKind.Recommended, where);
        AddDeps(m, obj, "conflicts", DependencyKind.Conflict, where);
        AddDeps(m, obj, "breaks", DependencyKind.Breaks, where);
        ReadIds(obj, "provides", where, m.Provides);
        if (m.Provides.Contains(id))
            throw new LoadException(where + ": provides must not repeat the mod's own ID " + id);
        ReadIds(obj, "platforms", where, m.Platforms);
        ReadIds(obj, "gameBuilds", where, m.GameBuilds);
        foreach (string key in obj.Keys)
            throw new LoadException(where + ": unknown field '" + key + "'. Put extension metadata in custom.");
        if (m.Entrypoints.Count != 0 && m.Assembly == null)
            throw new LoadException(where + ": entrypoints need an assembly");
        return m;
    }

    public string ContactText()
    {
        if (Contact.Count == 0)
            return null;
        List<string> lines = new List<string>();
        for (int i = 0; i < Contact.Count; ++i)
            lines.Add(Contact[i].Key + "\t" + Contact[i].Value);
        return string.Join("\n", lines);
    }

    public bool SupportsPlatform(string platform)
    {
        return Platforms.Count == 0 || Platforms.Contains(platform);
    }

    public bool RunsIn(bool dedicatedServer)
    {
        return Environment == "*" || Environment == (dedicatedServer ? "server" : "client");
    }

    private static bool Take(Dictionary<string, object> fields, string key, string where, out object value)
    {
        if (!fields.TryGetValue(key, out value))
            return false;
        if (value == null)
            throw new LoadException(where + ": " + key + " cannot be null");
        fields.Remove(key);
        return true;
    }

    private static void ReadIds(Dictionary<string, object> fields, string key, string where, List<string> ids)
    {
        if (!Take(fields, key, where, out object value))
            return;
        if (!(value is List<object> list) || list.Count == 0)
            throw new LoadException(where + ": " + key + " must be a nonempty list");
        for (int i = 0; i < list.Count; ++i)
        {
            string id = list[i] as string;
            if (!ValidId(id) || ids.Contains(id))
                throw new LoadException(where + ": " + key + "[" + i + "] must be a unique ID");
            ids.Add(id);
        }
    }

    private static void ReadPeople(Dictionary<string, object> obj, string key, string where, List<Person> people)
    {
        if (!Take(obj, key, where, out object value))
            return;
        if (!(value is List<object> list))
            throw new LoadException(where + ": " + key + " must be a list");
        for (int i = 0; i < list.Count; ++i)
        {
            string entry = where + ": " + key + "[" + i + "]";
            Dictionary<string, string> contact = null;
            object name = list[i];
            if (name is Dictionary<string, object> person)
            {
                person.TryGetValue("name", out name);
                if (person.TryGetValue("contact", out object links))
                    contact = ReadContact(links, entry);
            }

            if (!(name is string text) || !SingleLine(text))
                throw new LoadException(entry + " must be a name or an object with a name");
            people.Add(new Person(text, contact));
        }
    }

    private static void AddContact(Manifest m, Dictionary<string, object> obj, string where)
    {
        if (!Take(obj, "contact", where, out object value))
            return;
        foreach (KeyValuePair<string, string> link in ReadContact(value, where + ":"))
            m.Contact.Add(link);
    }

    private static Dictionary<string, string> ReadContact(object value, string where)
    {
        if (!(value is Dictionary<string, object> links))
            throw new LoadException(where + " contact must map names such as \"homepage\" to text");
        Dictionary<string, string> contact = new Dictionary<string, string>();
        foreach (KeyValuePair<string, object> link in links)
        {
            if (!SingleLine(link.Key) || !(link.Value is string text) || !SingleLine(text))
                throw new LoadException(where + " contact." + link.Key + " must be one line of text");
            contact.Add(link.Key, text);
        }

        return contact;
    }

    private static bool SingleLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;
        for (int i = 0; i < text.Length; ++i)
            if (char.IsControl(text[i]))
                return false;
        return true;
    }

    private static void AddEntrypoints(Manifest m, Dictionary<string, object> obj, string where)
    {
        if (!Take(obj, "entrypoints", where, out object e))
            return;
        if (!(e is Dictionary<string, object> keys))
            throw new LoadException(where + ": entrypoints must map keys such as \"main\" to lists of classes");
        foreach (KeyValuePair<string, object> key in keys)
        {
            if (key.Key.Trim().Length == 0)
                throw new LoadException(where + ": entrypoints must have nonempty keys");
            if (!(key.Value is List<object> list))
                throw new LoadException(where + ": entrypoints." + key.Key + " must be a list");
            for (int i = 0; i < list.Count; ++i)
            {
                string type = list[i] as string;
                string field = where + ": entrypoints." + key.Key + "[" + i + "]";
                if (type == null && list[i] is Dictionary<string, object> entry)
                {
                    type = Text(entry, "value", field, true);
                    foreach (string extra in entry.Keys)
                        throw new LoadException(field + ": unsupported field '" + extra + "'");
                }
                if (type == null || type.Trim().Length == 0)
                    throw new LoadException(field + " must be a class name");
                m.Entrypoints.Add(new KeyValuePair<string, string>(key.Key, type));
            }
        }
    }

    private static void AddDeps(Manifest m, Dictionary<string, object> obj, string key, DependencyKind kind,
        string where)
    {
        if (!Take(obj, key, where, out object d))
            return;
        if (!(d is Dictionary<string, object> deps))
            throw new LoadException(where + ": " + key + " must map mod ids to versions");
        foreach (KeyValuePair<string, object> e in deps)
        {
            if (!ValidId(e.Key))
                throw new LoadException(where + ": invalid mod id in " + key + ": " + e.Key);
            string field = where + ": " + key + "." + e.Key;
            string range;
            if (e.Value is List<object> alternatives)
            {
                List<string> ranges = new List<string>();
                for (int i = 0; i < alternatives.Count; ++i)
                    ranges.Add(alternatives[i] as string ??
                               throw new LoadException(field + " must contain a version range"));
                range = string.Join(" || ", ranges);
            }
            else
            {
                range = e.Value as string ?? throw new LoadException(field + " must contain a version range");
            }

            if (!VersionRange.Valid(range))
                throw new LoadException(field + " has bad version range \"" + range + "\"");
            m.Depends.Add(new ModDependency(e.Key, range, kind));
        }
    }

    private static bool ValidPath(string path, string extension)
    {
        if (path.Length == 0 || path[0] == '/' || path.Contains('\\') || path.Contains(':') ||
            !path.EndsWith(extension, System.StringComparison.Ordinal))
            return false;
        for (int i = 0; i < path.Length; ++i)
            if (path[i] < ' ')
                return false;
        string[] parts = path.Split('/');
        for (int i = 0; i < parts.Length; ++i)
            if (parts[i].Length == 0 || parts[i] == "." || parts[i] == "..")
                return false;
        return true;
    }

    private static string Text(Dictionary<string, object> obj, string key, string where, bool required)
    {
        if (!Take(obj, key, where, out object v))
        {
            if (required)
                throw new LoadException(where + ": missing \"" + key + "\"");
            return null;
        }

        if (!(v is string s))
            throw new LoadException(where + ": \"" + key + "\" must be text");
        return s;
    }

    public static bool ValidId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64)
            return false;
        for (int i = 0; i < id.Length; ++i)
        {
            char c = id[i];
            if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_'))
                return false;
        }

        return true;
    }
}
