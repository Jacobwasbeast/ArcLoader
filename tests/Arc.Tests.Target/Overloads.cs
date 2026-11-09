namespace Arc.Tests.Target;

public class Overloads
{
    public string Pick(int x)
    {
        return "int";
    }

    public string Pick(string x)
    {
        return "string";
    }
}
