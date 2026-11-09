namespace Arc;

public sealed class Person
{
    private readonly string mName;

    public Person(string name)
    {
        mName = name ?? "";
    }

    public string getName()
    {
        return mName;
    }
}
