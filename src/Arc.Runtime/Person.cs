using System.Collections.Generic;

namespace Arc;

public sealed class Person
{
    public Person(string name)
    {
        Name = name ?? "";
    }

    public string Name { get; }

    internal static List<Person> Decode(string names)
    {
        List<Person> people = new List<Person>();
        if (string.IsNullOrEmpty(names))
            return people;
        string[] parts = names.Split('\n');
        for (int i = 0; i < parts.Length; ++i)
            if (parts[i].Length != 0)
                people.Add(new Person(parts[i]));
        return people;
    }
}
