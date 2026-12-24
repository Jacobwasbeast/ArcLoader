using System;
using System.IO;

namespace Arc.Host.Tests;

[Collection("console")]
public sealed class ContentCheckTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("arc-content-");

    private void Write(string path, string text)
    {
        string file = Path.Combine(_root.FullName, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, text);
    }

    private string Check(bool expected)
    {
        TextWriter original = Console.Error;
        var output = new StringWriter();
        Console.SetError(output);
        try
        {
            Assert.Equal(expected, ContentCheck.Run(_root.FullName));
        }
        finally
        {
            Console.SetError(original);
        }

        return output.ToString();
    }

    [Fact]
    public void ABrokenFileNamesItsLine()
    {
        Write("data/gems/recipes/ruby.json", "{\n  \"type\": \"a\",\n}");
        Assert.Contains("ruby.json(3,1): error ARC026", Check(false));
    }

    [Fact]
    public void AMissingTextureWarnsWithoutStoppingTheBuild()
    {
        Write("assets/gems/textures/item/ruby.png", "");
        Write("assets/gems/models/item/ruby.json",
            "{\"parent\":\"item/generated\",\"textures\":{\"layer0\":\"gems:item/ruby\",\"layer1\":\"gems:item/rubby\"}}");
        Write("assets/gems/blockstates/ore.json",
            "{\"variants\":{\"\":[{\"model\":\"gems:block/ore\"},{\"model\":\"minecraft:block/stone\"}]}}");
        string output = Check(true);
        Assert.Contains("gems:item/rubby has no file at assets/gems/textures/item/rubby.png", output);
        Assert.Contains("gems:block/ore has no file at assets/gems/models/block/ore.json", output);
        Assert.DoesNotContain("gems:item/ruby has", output);
        Assert.DoesNotContain("stone", output);
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
