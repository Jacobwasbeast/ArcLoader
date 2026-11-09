namespace ArcSelfTest;

public abstract class Animal
{
    public static int Created;

    protected Animal()
    {
        ++Created;
    }

    public abstract string Speak();

    public virtual string Describe()
    {
        return "animal";
    }
}
