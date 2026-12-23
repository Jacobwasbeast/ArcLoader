using System.Collections.Generic;
using System.IO;

namespace Arc.Loader;

public static class WiiUAssemblies
{
    public static string[] Aliases(List<ModEntry> builtIn)
    {
        List<string> names = new List<string>
        {
            "ConsolesForever.Common", "ConsolesForever.Server", "ConsolesForever",
            "ConsolesForever.Platform.WiiU", "Arc.Runtime", "Arc.Game"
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
