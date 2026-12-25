using System;
using System.IO;
using System.Text;

namespace Arc.Host;

internal sealed class ConsoleGame
{
    private const int IdLength = 16;

    private ConsoleGame(ConsoleDevice device, string folder, string program)
    {
        Device = device;
        Folder = folder;
        Program = program;
    }

    public ConsoleDevice Device { get; }

    public string Folder { get; }

    public string Program { get; }

    public string Assembly => Path.Combine(Folder, Device.Assembly + ".dll");

    public string Bundled => Path.Combine(Folder, "bundled");

    public static ConsoleGame Open(ConsoleDevice device, string path)
    {
        path = Path.GetFullPath(path);
        bool unpacked = Directory.Exists(path);
        string folder = unpacked ? path : Unpack(device, path);
        string program = unpacked || device.PackagesProgram ? Path.Combine(folder, device.Program) : path;
        return new ConsoleGame(device, folder, program);
    }

    public void Export(string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(Folder, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(destination, Path.GetRelativePath(Folder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.Copy(file, copy, true);
        }

        if (!Device.PackagesProgram)
            File.WriteAllBytes(Path.Combine(destination, Device.Program), Switch2Program.ReadData(Program));
    }

    private static string Unpack(ConsoleDevice device, string path)
    {
        using var files = new PackagedFiles(path);
        string id = Encoding.ASCII.GetString(files.ReadFile(device.PackagedFolder + "/build.id"));
        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create), "ArcLoader", device.Id);
        string folder = Path.Combine(cache, id[..IdLength]);
        if (Directory.Exists(folder))
            return folder;
        Directory.CreateDirectory(cache);
        foreach (string old in Directory.GetDirectories(cache))
            Directory.Delete(old, true);
        string fresh = folder + ".new";
        files.Extract(device.PackagedFolder, fresh);
        Directory.Move(fresh, folder);
        return folder;
    }
}
