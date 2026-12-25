using System.Collections.Generic;

namespace Arc.Loader;

public static class BuiltInMods
{
    public const string LoaderId = "arcloader";
    public const string GameId = "consolesforever";
    public const string LoaderIcon = "assets/arcloader/icon.png";

    public static List<ModEntry> Create(string loaderVersion, string gameVersion, string folder = "builtin",
        string assemblyName = null, byte[] assembly = null)
    {
        List<ModEntry> mods = new List<ModEntry>
        {
            new ModEntry
            {
                Manifest = new Manifest
                {
                    Id = LoaderId,
                    Name = "ArcLoader",
                    Version = loaderVersion,
                    Description = "The Arc mod loader",
                    Assembly = assemblyName,
                    Icon = LoaderIcon
                },
                Folder = folder,
                Assembly = assembly,
                BuiltIn = true
            }
        };
        if (gameVersion != null)
            mods.Add(new ModEntry
            {
                Manifest = new Manifest { Id = GameId, Name = "Consoles Forever", Version = gameVersion },
                Folder = "",
                BuiltIn = true
            });
        return mods;
    }
}
