using Arc.Metadata;
using Arc.Mixin;

namespace Arc.Host;

internal sealed record HookMatch(string Mod, string Handler, string Assembly, string Target, string Resolved,
    string Kind, string At, string Call, string Group, int Priority, int Ordinal, bool After, bool Active,
    int Matches, int Selected)
{
    public static HookMatch From(Module game, Injection hook, bool active)
    {
        string signature = null;
        if (active && hook.TargetMethod != 0)
            signature = game.MethodKey(hook.TargetMethod) + " -> " + game.MethodSignature(hook.TargetMethod).Return.Describe(game);
        return new HookMatch(hook.Mod.Id, hook.Mod.Module.MethodKey(hook.Handler), game.AssemblyName,
            hook.TargetType + "::" + hook.Method, signature, hook.Kind.ToString(),
            hook.Kind == InjectionKind.Inject ? hook.At.ToString() : null, hook.Target, hook.GroupName,
            hook.Priority, hook.Ordinal, hook.After, active, hook.MatchCount, hook.SelectedCount);
    }

    public override string ToString()
    {
        string selector = Kind + (At == null ? "" : " " + At) + (Call == null ? "" : " " + Call);
        if (Ordinal >= 0)
            selector += " ordinal " + Ordinal;
        if (After)
            selector += " after";
        if (Group != null)
            selector += " group " + Group;
        string binding = Active ? Resolved ?? "missing target" : "unused";
        return $"{Mod}: {Handler} => {Assembly} {Target} [{selector}, priority {Priority}] {binding}, {Selected} selected of {Matches}";
    }
}
