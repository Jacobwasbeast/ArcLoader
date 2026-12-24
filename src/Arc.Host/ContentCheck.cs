using System;
using System.IO;
using System.Text.Json;

namespace Arc.Host;

internal sealed class ContentCheck
{
    private readonly string _root;
    private bool _failed;

    private ContentCheck(string root)
    {
        _root = root;
    }

    public static bool Run(string folder)
    {
        var check = new ContentCheck(Path.GetFullPath(folder));
        check.ReadAll("assets");
        check.ReadAll("data");
        return !check._failed;
    }

    private void ReadAll(string directory)
    {
        string start = Path.Combine(_root, directory);
        if (!Directory.Exists(start))
            return;
        string[] files = Directory.GetFiles(start, "*", SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);
        foreach (string file in files)
            if (file.EndsWith(".json", StringComparison.Ordinal) || file.EndsWith(".mcmeta", StringComparison.Ordinal))
                Read(file);
    }

    private void Read(string file)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(File.ReadAllBytes(file));
        }
        catch (JsonException error)
        {
            _failed = true;
            string message = error.Message;
            int position = message.IndexOf(" LineNumber:", StringComparison.Ordinal);
            if (position >= 0)
                message = message.Substring(0, position);
            Console.Error.WriteLine(file + "(" + (error.LineNumber + 1) + "," + (error.BytePositionInLine + 1) +
                                    "): error ARC026: " + message);
            return;
        }

        using (document)
        {
            string[] path = Path.GetRelativePath(_root, file).Replace('\\', '/').Split('/');
            if (path.Length < 4 || path[0] != "assets" || document.RootElement.ValueKind != JsonValueKind.Object)
                return;
            if (path[2] == "models")
                CheckModel(file, document.RootElement);
            else if (path[2] == "blockstates")
                CheckState(file, document.RootElement);
        }
    }

    private void CheckModel(string file, JsonElement model)
    {
        if (model.TryGetProperty("parent", out JsonElement parent))
            CheckReference(file, parent, "models", ".json");
        if (model.TryGetProperty("textures", out JsonElement textures) && textures.ValueKind == JsonValueKind.Object)
            foreach (JsonProperty texture in textures.EnumerateObject())
                CheckReference(file, texture.Value, "textures", ".png");
        if (!model.TryGetProperty("overrides", out JsonElement overrides) ||
            overrides.ValueKind != JsonValueKind.Array)
            return;
        foreach (JsonElement entry in overrides.EnumerateArray())
            if (entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("model", out JsonElement target))
                CheckReference(file, target, "models", ".json");
    }

    private void CheckState(string file, JsonElement state)
    {
        if (state.TryGetProperty("variants", out JsonElement variants) && variants.ValueKind == JsonValueKind.Object)
            foreach (JsonProperty variant in variants.EnumerateObject())
                CheckVariant(file, variant.Value);
        if (!state.TryGetProperty("multipart", out JsonElement parts) || parts.ValueKind != JsonValueKind.Array)
            return;
        foreach (JsonElement part in parts.EnumerateArray())
            if (part.ValueKind == JsonValueKind.Object && part.TryGetProperty("apply", out JsonElement apply))
                CheckVariant(file, apply);
    }

    private void CheckVariant(string file, JsonElement variant)
    {
        if (variant.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement choice in variant.EnumerateArray())
                CheckVariant(file, choice);
        }
        else if (variant.ValueKind == JsonValueKind.Object && variant.TryGetProperty("model", out JsonElement model))
            CheckReference(file, model, "models", ".json");
    }

    private void CheckReference(string file, JsonElement value, string kind, string extension)
    {
        if (value.ValueKind != JsonValueKind.String)
            return;
        string name = value.GetString();
        int colon = name.IndexOf(':');
        if (colon <= 0)
            return;
        string space = Path.Combine(_root, "assets", name.Substring(0, colon));
        if (!Directory.Exists(space) ||
            File.Exists(Path.Combine(space, kind, name.Substring(colon + 1) + extension)))
            return;
        Console.Error.WriteLine(file + ": warning ARC027: " + name + " has no file at assets/" +
                                name.Substring(0, colon) + "/" + kind + "/" + name.Substring(colon + 1) + extension);
    }
}
