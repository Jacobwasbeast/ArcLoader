using System.Collections.Generic;

namespace Arc.Loader;

public interface IModFiles
{
    List<string> Directories(string path);
    bool Exists(string path);
    byte[] Read(string path);
}
