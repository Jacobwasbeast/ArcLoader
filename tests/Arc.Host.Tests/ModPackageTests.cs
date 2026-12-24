using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Arc.Host.Tests;

public sealed class ModPackageTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("arc-package-");

    private string Mod(string name, DateTime time)
    {
        string folder = Path.Combine(_root.FullName, name);
        Directory.CreateDirectory(Path.Combine(folder, "data", "gems"));
        File.WriteAllText(Path.Combine(folder, "arc.mod.json"),
            "{\"schemaVersion\":1,\"id\":\"gems\",\"version\":\"1.2.0\"}");
        string data = Path.Combine(folder, "data", "gems", "ruby.json");
        File.WriteAllText(data, "{}");
        File.SetLastWriteTimeUtc(data, time);
        return folder;
    }

    [Fact]
    public void TheSameFilesGiveTheSamePackage()
    {
        string first = Path.Combine(_root.FullName, "first");
        string second = Path.Combine(_root.FullName, "second");
        Assert.Equal(0, ModPackage.Run(Mod("a", new DateTime(2020, 1, 1)), first));
        Assert.Equal(0, ModPackage.Run(Mod("b", new DateTime(2024, 6, 1)), second));
        string file = Path.Combine(first, "gems-1.2.0.zip");
        Assert.Equal(File.ReadAllBytes(file), File.ReadAllBytes(Path.Combine(second, "gems-1.2.0.zip")));
        using ZipArchive archive = ZipFile.OpenRead(file);
        IEnumerable<string> names = archive.Entries.Select(entry => entry.FullName);
        Assert.Equal(new[] { "gems/arc.mod.json", "gems/data/gems/ruby.json" }, names);
    }

    [Fact]
    public void APackageCannotLandInsideItsOwnMod()
    {
        string folder = Mod("a", DateTime.UtcNow);
        Assert.Equal(2, ModPackage.Run(folder, Path.Combine(folder, "release")));
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
