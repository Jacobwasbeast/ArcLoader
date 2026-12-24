using System.Collections.Generic;
using Arc.Metadata;

namespace Arc.Mixin;

public sealed class Weaver
{
    private readonly Module _game;
    private readonly Importer _import;
    private List<Module> _libraries;
    private readonly List<ModSource> _mods = new List<ModSource>();
    private readonly List<Injection> _injections = new List<Injection>();
    private readonly List<string> _errors = new List<string>();
    private BootstrapWriter _bootstrap;
    private System.Func<Injection, bool> _claims;
    private ICollection<string> _loaded = new List<string>();

    public Weaver(Image game)
    {
        _game = new Module(game);
        _import = new Importer(_game);
    }

    public Module Game => _game;

    public void Bootstrap(List<BootEntry> entries, string gameDir = null, string configDir = null,
        string platform = null)
    {
        _bootstrap = new BootstrapWriter(_game, _import, _mods, entries, gameDir, configDir, platform);
    }

    public void AliasGame(string assembly)
    {
        _import.Alias(assembly);
    }

    public void AddLibrary(Module library)
    {
        _libraries ??= new List<Module>();
        _libraries.Add(library);
    }

    public void AddMod(string id, Image image)
    {
        ReadMod(id, image, false);
    }

    public byte[] AddBundledMod(string id, Image image)
    {
        return ReadMod(id, image, true) ? image.Write() : null;
    }

    private bool ReadMod(string id, Image image, bool bundled)
    {
        ModSource mod = new ModSource { Id = id, Module = new Module(image), Order = _mods.Count };
        _mods.Add(mod);
        InjectionReader.Collect(mod, _injections, _errors);
        return MemberAccess.Bind(mod, _import, bundled, _errors);
    }

    public void ClaimOnly(System.Func<Injection, bool> claims)
    {
        _claims = claims;
    }

    public void SetLoaded(ICollection<string> modIds)
    {
        _loaded = modIds;
    }

    public WeaveResult Weave()
    {
        WeaveResult result = new WeaveResult();
        TargetResolver resolver = new TargetResolver(_game);
        MethodWeaver writer = new MethodWeaver(_game, _import, resolver);
        result.Errors.AddRange(_errors);
        Dictionary<uint, List<Injection>> byTarget = new Dictionary<uint, List<Injection>>();
        List<uint> order = new List<uint>();
        for (int i = 0; i < _injections.Count; ++i)
        {
            Injection inj = _injections[i];
            if (_claims != null && !_claims(inj))
                continue;
            try
            {
                if (inj.WhenUsed != null && !HasConsumer(inj) ||
                    inj.Conditions != null && !inj.Conditions.TrueForAll(condition => condition.Holds(_loaded)))
                {
                    result.Unused.Add(inj);
                    continue;
                }

                uint mm = inj.Mod.Module.MethodFlags(inj.Handler);
                if ((mm & 0x10) == 0)
                    throw new WeaveException("handler must be static");
                if ((mm & 7) != 6)
                    throw new WeaveException("handler must be public");
                inj.ValidateSelector();
                uint? target = resolver.ResolveTarget(inj);
                if (!target.HasValue)
                {
                    inj.CheckMatches(0);
                    result.Injections.Add(inj);
                    continue;
                }

                inj.TargetMethod = target.Value;
                if (!byTarget.TryGetValue(inj.TargetMethod, out List<Injection> list))
                {
                    list = new List<Injection>();
                    byTarget[inj.TargetMethod] = list;
                    order.Add(inj.TargetMethod);
                }

                list.Add(inj);
                result.Injections.Add(inj);
            }
            catch (WeaveException e)
            {
                result.Errors.Add(inj.Where + ": " + e.Message);
            }
        }

        for (int i = 0; i < order.Count; ++i)
        {
            uint target = order[i];
            List<Injection> list = byTarget[target];
            SortInjections(list);
            try
            {
                if (writer.Weave(target, list))
                    result.ChangedMethods.Add(target);
            }
            catch (WeaveException e)
            {
                result.Errors.Add(_game.MethodKey(target) + ": " + e.Message);
            }
            catch (MetadataException e)
            {
                result.Errors.Add(_game.MethodKey(target) + ": " + e.Message);
            }
        }

        if (result.Ok)
            HookGroup.Validate(result.Injections, result.Errors);

        if (_bootstrap != null)
        {
            try
            {
                _bootstrap.Write(result.ChangedMethods);
            }
            catch (WeaveException e)
            {
                result.Errors.Add("bootstrap: " + e.Message);
            }
        }

        if (result.Errors.Count == 0)
            result.Image = _game.Image.Write();
        return result;
    }

    private bool HasConsumer(Injection inj)
    {
        for (int w = 0; w < inj.WhenUsed.Count; ++w)
        {
            string member = inj.WhenUsed[w];
            int split = member.IndexOf("::", System.StringComparison.Ordinal);
            if (split <= 0)
                throw new WeaveException("WhenUsed needs \"Type::member\", got \"" + member + "\"");
            string type = member.Substring(0, split);
            string name = member.Substring(split + 2);
            for (int i = 0; i < _mods.Count; ++i)
                if (_mods[i] != inj.Mod && _mods[i].Module.ReferencesMember(type, name))
                    return true;
            if (_libraries != null)
                foreach (Module library in _libraries)
                    if (library.ReferencesMember(type, name))
                        return true;
        }

        return false;
    }

    private static void SortInjections(List<Injection> list)
    {
        for (int i = 1; i < list.Count; ++i)
        {
            Injection x = list[i];
            int j = i - 1;
            while (j >= 0 && Compare(list[j], x) > 0)
            {
                list[j + 1] = list[j];
                --j;
            }

            list[j + 1] = x;
        }
    }

    private static int Compare(Injection a, Injection b)
    {
        if (a.Priority != b.Priority)
            return a.Priority < b.Priority ? -1 : 1;
        if (a.Mod.Order != b.Mod.Order)
            return a.Mod.Order < b.Mod.Order ? -1 : 1;
        if (a.Handler != b.Handler)
            return a.Handler < b.Handler ? -1 : 1;
        return 0;
    }
}
