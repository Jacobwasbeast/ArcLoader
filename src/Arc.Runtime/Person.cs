using System.Collections.Generic;

namespace Arc;

public sealed class Person
{
    private readonly Dictionary<string, string> _contact;

    public Person(string name, Dictionary<string, string> contact = null)
    {
        Name = name ?? "";
        _contact = contact;
    }

    public string Name { get; }

    public Dictionary<string, string> Contact =>
        _contact == null ? new Dictionary<string, string>() : new Dictionary<string, string>(_contact);

    internal static string Encode(List<Person> people)
    {
        List<string> lines = new List<string>();
        for (int i = 0; i < people.Count; ++i)
        {
            string line = people[i].Name;
            foreach (KeyValuePair<string, string> link in people[i].Contact)
                line += "\t" + link.Key + "\t" + link.Value;
            lines.Add(line);
        }

        return string.Join("\n", lines);
    }

    internal static List<Person> Decode(string text)
    {
        List<Person> people = new List<Person>();
        if (string.IsNullOrEmpty(text))
            return people;
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; ++i)
        {
            string[] fields = lines[i].Split('\t');
            Dictionary<string, string> contact = fields.Length == 1 ? null : new Dictionary<string, string>();
            for (int f = 1; f + 1 < fields.Length; f += 2)
                contact[fields[f]] = fields[f + 1];
            people.Add(new Person(fields[0], contact));
        }

        return people;
    }
}
