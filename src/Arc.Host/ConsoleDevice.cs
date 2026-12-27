using System;
using System.IO;

namespace Arc.Host;

internal sealed class ConsoleDevice
{
    private static readonly ConsoleDevice[] s_all =
    {
        new ConsoleDevice
        {
            Id = "wiiu", Name = "Wii U", Property = "ArcWiiU", Assembly = "T4WiiU", Program = "game.rpl", PackagesProgram = true,
            IsBigEndian = true,
            PackagedFolder = "content/arc", GameRoot = "/vol/external01/wiiu/ConsolesForever"
        },
        new ConsoleDevice
        {
            Id = "switch2", Name = "Switch 2", Property = "ArcSwitch2", Assembly = "ConsolesForever.Switch2",
            Program = "game.nro",
            PackagedFolder = "arc", GameRoot = "sdmc:/switch/ConsolesForever"
        }
    };

    public static ReadOnlySpan<ConsoleDevice> All => s_all;

    public string Id { get; private init; }

    public string Name { get; private init; }

    public string Property { get; private init; }

    public string Assembly { get; private init; }

    public string Program { get; private init; }

    public bool PackagesProgram { get; private init; }

    public bool IsBigEndian { get; private init; }

    public string PackagedFolder { get; private init; }

    public string GameRoot { get; private init; }

    public static ConsoleDevice Find(string id)
    {
        return Array.Find(s_all, device => device.Id == id);
    }

    public static ConsoleDevice ForAssembly(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        return Array.Find(s_all, device => device.Assembly == name)
               ?? throw new Arc.Loader.LoadException(path + " is not a console game assembly");
    }
}
