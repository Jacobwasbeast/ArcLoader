namespace ArcSelfTest;

public sealed class Cat : Animal
{
    public override string Speak()
    {
        return "meow";
    }

    public override string Describe()
    {
        return base.Describe() + ":cat";
    }
}
