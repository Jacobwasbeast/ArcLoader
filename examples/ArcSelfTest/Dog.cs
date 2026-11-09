namespace ArcSelfTest;

public sealed class Dog : Animal, INamed
{
    private readonly string mName;

    public Dog(string name)
    {
        mName = name;
    }

    public string Name => mName;

    public override string Speak()
    {
        return mName + " says woof";
    }
}
