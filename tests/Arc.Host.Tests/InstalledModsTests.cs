using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Arc.Loader;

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
    public void AddingAPackageReplacesOldAndDamagedVersions()
    {
        Write("mods", "slots", "1.0.0");
        string made = Path.Combine(_root, "packages");
        Directory.CreateDirectory(made);
        Assert.Equal(0, Program.Main(new[] { "--package", Write("build", "slots", "1.1.0"), made }));
        ModsFolder mods = new ModsFolder(Mods);
        mods.SetEnabled("slots", false);
        byte[] package = File.ReadAllBytes(Path.Combine(made, "slots-1.1.0.zip"));
        Assert.Equal("1.1.0", Assert.Single(mods.Add(new MemoryStream(package))).Manifest.Version);
        File.WriteAllText(Path.Combine(Mods, "slots", Discovery.ManifestName), "damaged");
        Assert.Empty(mods.Read(new List<string>()));
        mods.Add(new MemoryStream(package));
        ModEntry installed = Assert.Single(mods.Read(new List<string>()));
        Assert.Equal("1.1.0", installed.Manifest.Version);
        Assert.Equal("slots", Assert.Single(mods.Disabled()));
        mods.Remove(installed);
        Assert.Empty(mods.Read(new List<string>()));
        Assert.Empty(mods.Disabled());
    }

    [Fact]
    public void AFileThatIsNotAModChangesNothing()
    {
        Write("mods", "slots", "1.0.0");
        ModsFolder mods = new ModsFolder(Mods);
        Assert.Throws<LoadException>(() => mods.Add(new MemoryStream(new byte[100])));
        MemoryStream picture = new MemoryStream();
        using (var archive = new ZipArchive(picture, ZipArchiveMode.Create, true))
            archive.CreateEntry("photo.png");
        Assert.Throws<LoadException>(() => mods.Add(picture));
        Assert.Equal("1.0.0", Assert.Single(mods.Read(new List<string>())).Manifest.Version);
        Assert.Single(Directory.GetFileSystemEntries(Mods));
    }

    [Fact]
    public void PackagesLeftInTheFolderAreAdded()
    {
        Write("mods", "slots", "1.0.0");
        Assert.Equal(0, Program.Main(new[] { "--package", Write("build", "slots", "1.1.0"), Mods }));
        Write(Path.Combine("mods", "tools-1.0.0"), "tools", "1.0.0");
        string broken = Path.Combine(Mods, "Broken.ZIP");
        File.WriteAllBytes(broken, new byte[100]);
        ModsFolder mods = new ModsFolder(Mods);
        List<string> errors = new List<string>();
        mods.AddPackages(errors);
        Assert.Contains("Broken.ZIP", Assert.Single(errors));
        Assert.Equal(broken, Assert.Single(Directory.GetFiles(Mods)));
        IEnumerable<string> found = mods.Read(errors).Select(mod => mod.Label);
        Assert.Equal(new[] { "slots 1.1.0", "tools 1.0.0" }, found);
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

    [Fact]
    public void ALibraryIsIncludedAsAModOfItsOwn()
    {
        string mod = Write("build", "packs", "1.0.0");
        string library = Path.Combine(_root, "Example.Sounds.dll");
        File.Copy(typeof(InstalledModsTests).Assembly.Location, library);
        Assert.Equal(0, Program.Main(new[] { "--include", mod, "--library", library, "1.2.3.4" }));
        string manifest = Path.Combine(mod, "mods", "example-sounds", "arc.mod.json");
        Manifest made = Manifest.Parse(File.ReadAllText(manifest), manifest);
        Assert.Equal(("example-sounds", "1.2.3", "Example.Sounds.dll"), (made.Id, made.Version, made.Assembly));
        Assert.True(File.Exists(Path.Combine(mod, "mods", "example-sounds", made.Assembly)));
    }
}
