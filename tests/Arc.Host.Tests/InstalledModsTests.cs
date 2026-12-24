using System;
using System.IO;

namespace Arc.Host.Tests;

public sealed class InstalledModsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("arc-mods-").FullName;

    private string Mods => Path.Combine(_root, "mods");

    public void Dispose()
    {
        Directory.Delete(_root, true);
    }

    private string Write(string folder, string id, string version)
    {
        string path = Path.Combine(_root, folder, id);
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "arc.mod.json"),
            "{\"id\":\"" + id + "\",\"version\":\"" + version + "\"}");
        return path;
    }

    [Fact]
    public void TurningAModOffCanBeUndone()
    {
        Write("mods", "slots", "1.0.0");
        string off = Path.Combine(Mods, "disabled.txt");
        Assert.Equal(0, Program.Main(new[] { "--disable", Mods, "slots" }));
        Assert.Equal("slots\n", File.ReadAllText(off));
        Assert.Equal(0, Program.Main(new[] { "--enable", Mods, "slots" }));
        Assert.False(File.Exists(off));
        Assert.Equal(2, Program.Main(new[] { "--enable", Mods, "slots" }));
        Assert.Equal(2, Program.Main(new[] { "--disable", Mods, "missing" }));
    }

    [Fact]
    public void ASetNoticesEveryDifference()
    {
        string mod = Write("mods", "slots", "1.0.0");
        string set = Path.Combine(_root, "set.json");
        Assert.Equal(0, Program.Main(new[] { "--export-set", Mods, set }));
        Assert.Equal(0, Program.Main(new[] { "--check-set", Mods, set }));
        File.WriteAllText(Path.Combine(mod, "extra.txt"), "changed");
        Assert.Equal(3, Program.Main(new[] { "--check-set", Mods, set }));
        File.Delete(Path.Combine(mod, "extra.txt"));
        Assert.Equal(0, Program.Main(new[] { "--check-set", Mods, set }));
        Write("mods", "other", "1.0.0");
        Assert.Equal(3, Program.Main(new[] { "--check-set", Mods, set }));
    }

    [Fact]
    public void IncludingAgainReplacesTheOldCopies()
    {
        string mod = Write("build", "packs", "1.0.0");
        string slots = Write("build", "slots", "1.0.0");
        string tools = Write("build", "tools", "1.0.0");
        Assert.Equal(0, Program.Main(new[] { "--include", mod, slots }));
        Assert.True(File.Exists(Path.Combine(mod, "mods", "slots", "arc.mod.json")));
        Assert.Equal(0, Program.Main(new[] { "--include", mod, tools }));
        Assert.False(Directory.Exists(Path.Combine(mod, "mods", "slots")));
        Assert.True(File.Exists(Path.Combine(mod, "mods", "tools", "arc.mod.json")));
    }
}
