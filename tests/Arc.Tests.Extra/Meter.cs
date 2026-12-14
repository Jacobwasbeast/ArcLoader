using System.Collections.Generic;
using Arc.Tests.Target;

namespace Arc.Tests.Extra;

public class Meter
{
    public List<string> Log = new List<string>();

    public int Read(Counter counter)
    {
        Log.Add("read " + counter.Value);
        return counter.Value;
    }
}