using System.Collections.Generic;

namespace Arc.Tests.Target;

public class Widget
{
    private string _name;
    public List<string> Log = new List<string>();

    public Widget(string name)
    {
        _name = name;
        Record("ctor");
    }

    private void Record(string message)
    {
        Log.Add(message);
    }

    public void AddParts(List<string> parts)
    {
        foreach (string part in parts)
            Record(part);
    }
}
