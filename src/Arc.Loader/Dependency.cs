using System.Collections.Generic;
using System.Text;

namespace Arc.Loader;

public sealed class Dependency
{
    public string Id;
    public string Range;
    public bool Optional;

    public static string Encode(List<Dependency> depends)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < depends.Count; ++i)
        {
            if (i != 0)
                text.Append('\n');
            text.Append(depends[i].Id).Append('\t').Append(depends[i].Range).Append('\t').Append(depends[i].Optional ? "?" : "!");
        }
        return text.ToString();
    }
}
