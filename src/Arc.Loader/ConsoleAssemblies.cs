using System.Collections.Generic;
using System.IO;

namespace Arc.Loader;

public static class ConsoleAssemblies
{
    public static string[] Aliases(List<ModEntry> builtIn)
    {
        List<string> names = new List<string>
        {
            "ConsolesForever.Common", "ConsolesForever.Server", "ConsolesForever",
            "ConsolesForever.Platform.WiiU", "ConsolesForever.Platform.Pc", "Arc.Runtime", "Arc.Game"
        };
        for (int i = 0; i < builtIn.Count; ++i)
        {
            string assembly = builtIn[i].Manifest.Assembly;
            if (assembly != null)
                names.Add(Path.GetFileNameWithoutExtension(assembly));
        }

        return names.ToArray();
    }
}
