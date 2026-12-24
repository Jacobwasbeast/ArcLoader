using System.Collections.Generic;
using System.Text;
using Arc.Metadata;
using Arc.Mixin;

namespace Arc.Loader;

public static class Pipeline
{
    public static WeaveResult Weave(string gameName, byte[] game, LoadPlan plan)
    {
        Weaver weaver = new Weaver(Image.Read(gameName, game));
        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            ModEntry e = plan.Mods[i];
            if (e.Assembly != null)
                weaver.AddMod(e.Manifest.Id, Image.Read(e.Manifest.Id, e.Assembly));
        }

        return weaver.Weave();
    }

    public static WeaveSetResult WeaveSet(string[] names, byte[][] games, LoadPlan plan, string[] absent = null)
    {
        return WeaveSet(names, games, plan, absent, null);
    }

    public static WeaveSetResult WeaveSet(string[] names, byte[][] games, LoadPlan plan, string[] absent,
        IEnumerable<Module> libraries)
    {
        return WeaveSet(names, games, plan, absent, libraries, null);
    }

    public static WeaveSetResult WeaveSet(string[] names, byte[][] games, LoadPlan plan, string[] absent,
        IEnumerable<Module> libraries, System.Action<Module, WeaveResult> inspect)
    {
        Weaver[] weavers = new Weaver[games.Length];
        for (int g = 0; g < games.Length; ++g)
            weavers[g] = new Weaver(Image.Read(names[g], games[g]));
        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            ModEntry e = plan.Mods[i];
            if (e.Assembly == null)
                continue;
            Image mod = Image.Read(e.Manifest.Id, e.Assembly);
            for (int g = 0; g < weavers.Length; ++g)
                weavers[g].AddMod(e.Manifest.Id, mod);
        }

        if (libraries != null)
            foreach (Module library in libraries)
                foreach (Weaver weaver in weavers)
                    weaver.AddLibrary(library);

        TargetOwners owners = new TargetOwners(weavers, absent ?? new string[0]);
        for (int g = 0; g < weavers.Length; ++g)
        {
            int index = g;
            weavers[g].ClaimOnly(inj => owners.Of(inj) == index);
        }

        WeaveSetResult result = new WeaveSetResult();
        HashSet<string> reported = new HashSet<string>();
        for (int g = 0; g < weavers.Length; ++g)
        {
            WeaveResult woven = weavers[g].Weave();
            inspect?.Invoke(weavers[g].Game, woven);
            for (int i = 0; i < woven.Errors.Count; ++i)
                if (reported.Add(woven.Errors[i]))
                    result.Errors.Add(woven.Errors[i]);
            result.Injections.AddRange(woven.Injections);
            result.Unused.AddRange(woven.Unused);
            result.Assemblies.Add(new WovenAssembly
            {
                Name = names[g],
                Image = woven.Image,
                ChangedMethods = woven.ChangedMethods
            });
        }

        for (int i = 0; i < owners.Errors.Count; ++i)
            if (reported.Add(owners.Errors[i]))
                result.Errors.Add(owners.Errors[i]);
        return result;
    }

    private sealed class TargetOwners
    {
        private const int Absent = -2;

        private readonly Weaver[] _weavers;
        private readonly string[] _absent;
        private readonly Dictionary<string, int> _owners = new Dictionary<string, int>();
        public List<string> Errors { get; } = new List<string>();

        public TargetOwners(Weaver[] weavers, string[] absent)
        {
            _weavers = weavers;
            _absent = absent;
        }

        public int Of(Injection inj)
        {
            string key = inj.TargetType + "," + inj.TargetAssembly;
            if (!_owners.TryGetValue(key, out int owner))
            {
                owner = Resolve(inj);
                _owners[key] = owner;
            }

            if (owner == -1)
                Errors.Add(inj.Where + ": target type " + inj.TargetType +
                           " is in more than one game assembly; name its assembly, such as \""
                           + inj.TargetType + ", " + _weavers[First(inj.TargetType)].Game.AssemblyName + "\"");
            return owner;
        }

        private int First(string type)
        {
            for (int g = 0; g < _weavers.Length; ++g)
                if (_weavers[g].Game.FindType(type) != null)
                    return g;
            return 0;
        }

        private int Resolve(Injection inj)
        {
            for (int g = 0; g < _weavers.Length; ++g)
                if (_weavers[g].Game.AssemblyName == inj.TargetAssembly)
                    return g;
            if (System.Array.IndexOf(_absent, inj.TargetAssembly) >= 0)
                return Absent;
            int found = -1;
            for (int g = 0; g < _weavers.Length; ++g)
            {
                if (_weavers[g].Game.FindType(inj.TargetType) == null)
                    continue;
                if (found >= 0)
                    return -1;
                found = g;
            }

            return found < 0 ? 0 : found;
        }
    }

    public static WeaveResult WeaveBundled(string gameName, byte[] game, string[] aliases, LoadPlan plan,
        List<ModEntry> wovenMods, string gameDir = null, string configDir = null)
    {
        Weaver weaver = new Weaver(Image.Read(gameName, game));
        var owners = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
        owners[weaver.Game.AssemblyName] = gameName;
        for (int i = 0; i < aliases.Length; ++i)
        {
            weaver.AliasGame(aliases[i]);
            owners[aliases[i]] = gameName;
        }

        string loaderVersion = ArcVersion.Value;
        foreach (ModEntry entry in plan.Mods)
            if (entry.BuiltIn && entry.Manifest.Id == "arcloader")
                loaderVersion = entry.Manifest.Version;

        Image target = weaver.Game.Image;
        for (uint i = 1; i <= target.RowCount(TableId.AssemblyRef); ++i)
            owners[target.String(target.Row(TableId.AssemblyRef, i)[6])] = gameName;

        List<BootEntry> boot = new List<BootEntry>();
        Image bundle = null;
        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            ModEntry e = plan.Mods[i];
            Image image = null;
            if (e.BuiltIn)
            {
                if (bundle == null)
                {
                    bundle = Image.Read(gameName, game);
                    weaver.AddMod(e.Manifest.Id, bundle);
                }

                image = bundle;
            }
            else if (e.Assembly != null)
            {
                image = Image.Read(e.Manifest.Id, e.Assembly);
                string name = image.AssemblyName;
                if (owners.TryGetValue(name, out string owner))
                {
                    WeaveResult conflict = new WeaveResult();
                    conflict.Errors.Add(e.Manifest.Id + " and " + owner + " both use assembly " + name +
                                        ". Change AssemblyName in " + e.Manifest.Id + " and rebuild.");
                    return conflict;
                }

                owners.Add(name, e.Manifest.Id);
                byte[] bound = weaver.AddBundledMod(e.Manifest.Id, image);
                if (bound != null && !VersionRange.Satisfies(loaderVersion, ">=0.7.0"))
                {
                    WeaveResult incompatible = new WeaveResult();
                    incompatible.Errors.Add(e.Manifest.Id + ": UnsafeAccessor requires ArcLoader 0.7.0 or newer on Wii U. " +
                                            "This target includes " + loaderVersion + ".");
                    return incompatible;
                }

                wovenMods.Add(bound == null ? e : e.WithAssembly(bound));
            }
            else if (e.Manifest.Entrypoints.Count != 0)
                throw new LoadException(e.Manifest.Id + ": entrypoints need an assembly");

            boot.Add(new BootEntry
            {
                Id = e.Manifest.Id,
                Name = e.Manifest.Name,
                Version = e.Manifest.Version,
                Description = e.Manifest.Description,
                Folder = e.Folder,
                Authors = string.Join("\n", e.Manifest.Authors),
                Icon = e.Manifest.Icon,
                License = e.Manifest.License,
                Contact = e.Manifest.ContactText(),
                Custom = e.Manifest.Custom,
                Provides = e.Manifest.Provides,
                Depends = ModDependency.Encode(e.Manifest.Depends),
                Entrypoints = e.Manifest.Entrypoints,
                Assembly = image,
            });
        }

        weaver.Bootstrap(boot, gameDir, configDir, plan.Platform);
        return weaver.Weave();
    }

    public static ulong Hash(ulong h, byte[] data)
    {
        for (int i = 0; i < data.Length; ++i)
        {
            h ^= data[i];
            h *= 0x100000001b3UL;
        }

        return h;
    }

    public static ulong CacheKey(byte[] game, LoadPlan plan)
    {
        ulong h = 0xcbf29ce484222325UL;
        h = Hash(h, Encoding.UTF8.GetBytes(ArcVersion.Value));
        h = Hash(h, game);
        for (int i = 0; i < plan.Mods.Count; ++i)
        {
            ModEntry e = plan.Mods[i];
            h = Hash(h, Encoding.UTF8.GetBytes(e.Manifest.Id + "@" + e.Manifest.Version));
            if (e.Assembly != null)
                h = Hash(h, e.Assembly);
        }

        return h;
    }
}
