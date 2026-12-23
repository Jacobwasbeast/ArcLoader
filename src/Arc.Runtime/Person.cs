namespace Arc;

public sealed class Person
{
    public Person(string name)
    {
        Name = name ?? "";
    }

    public string Name { get; }
}
