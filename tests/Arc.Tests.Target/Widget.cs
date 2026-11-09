using System.Collections.Generic;

namespace Arc.Tests.Target;

public class Widget
{
    public string Name;
    public List<string> Log = new List<string>();

    public Widget(string name)
    {
        Name = name;
        Log.Add("ctor");
    }
}
