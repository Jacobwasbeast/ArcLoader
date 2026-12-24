using System.Collections.Generic;
using System.Globalization;
using Arc.Metadata;

namespace Arc.Mixin;

public sealed class Injection
{
    private int? _minMatches;

    public ModSource Mod { get; internal set; }
    public uint Handler { get; internal set; }
    public InjectionKind Kind { get; internal set; }
    public At At { get; internal set; }
    public string Method { get; internal set; }
    public string Target { get; internal set; }
    public int Argument { get; internal set; }
    public object Constant { get; internal set; }
    public int Ordinal { get; internal set; }
    public string From { get; internal set; }
    public string To { get; internal set; }
    internal List<LocalArgument> Locals { get; set; }
    public bool IsConditional => Conditions != null;
    public bool IsFieldWrite { get; internal set; }
    public int LocalCount => Locals?.Count ?? 0;
    internal MethodSig Signature { get; set; }
    internal HookGroup Group { get; set; }
    public string GroupName => Group?.Name;
    internal bool OptionalTarget => Group != null && MinMatches == 0;

    public int MinMatches
    {
        get => _minMatches ?? (Group == null ? 1 : 0);
        internal set => _minMatches = value;
    }

    public int MaxMatches { get; internal set; } = int.MaxValue;
    public int ExpectedMatches { get; internal set; } = -1;
    public int MatchCount { get; private set; }
    public int SkippedReturns { get; internal set; }
    public bool After { get; internal set; }
    public bool ExtendedArguments { get; internal set; }
    public int Priority { get; internal set; }
    public string TargetType { get; internal set; }
    public string TargetAssembly { get; internal set; }
    public uint TargetMethod { get; internal set; }
    public List<string> WhenUsed { get; internal set; }
    internal List<ModCondition> Conditions { get; set; }

    public int SelectedCount => Ordinal < 0 || MatchCount == 0 ? MatchCount : 1;

    internal bool Selects(int index)
    {
        return Ordinal < 0 || Ordinal == index;
    }

    public string Site
    {
        get
        {
            if (Kind == InjectionKind.ModifyArgument)
                return Target + " argument " + Argument;
            if (Kind != InjectionKind.ModifyConstant)
                return Target;
            if (Constant is string text)
                return "constant \"" + text + "\"";
            return "constant " + ((System.IFormattable)Constant).ToString(null, CultureInfo.InvariantCulture);
        }
    }

    internal bool AtInstruction => Kind == InjectionKind.Inject ? At == At.Invoke : Kind != InjectionKind.Overwrite;

    internal void ValidateSelector()
    {
        if (MinMatches < 0 || MaxMatches < MinMatches || ExpectedMatches < -1 || Ordinal < -1)
            throw new WeaveException("invalid match limits for " + (Target ?? Method));
        if (string.IsNullOrWhiteSpace(Method))
            throw new WeaveException("missing target method name");
        if ((From != null || To != null) && !AtInstruction)
            throw new WeaveException("From and To need a hook on a call, value or constant");
        if (Locals != null && (Kind == InjectionKind.Overwrite || Kind == InjectionKind.Inject && At == At.Head))
            throw new WeaveException("no local has a value at the start of a method");
        if (Kind == InjectionKind.ModifyArgument && Argument < 0)
            throw new WeaveException("the argument position starts at zero");
        if (Kind == InjectionKind.ModifyConstant && Constant == null)
            throw new WeaveException("a null constant cannot be selected");
    }

    internal string Location
    {
        get
        {
            if (Kind == InjectionKind.Overwrite)
                return "method body";
            if (Kind == InjectionKind.Redirect)
                return "redirect " + Target;
            if (Kind != InjectionKind.Inject)
                return Site;
            return At switch
            {
                At.Head => "method entry",
                At.Return => "return",
                At.Tail => "final return",
                At.Invoke => (After ? "after " : "before ") + Target,
                _ => throw new WeaveException("unknown injection point")
            };
        }
    }

    internal void CheckMatches(int count)
    {
        MatchCount = count;
        if (count < MinMatches)
            throw new WeaveException(Where + ": " + Location + " matched " + count + ", minimum is " + MinMatches);
        if (count > MaxMatches)
            throw new WeaveException(Where + ": " + Location + " matched " + count + ", maximum is " + MaxMatches);
        if (Ordinal >= count && count != 0)
            throw new WeaveException(Where + ": " + Location + " matched " + count + ", ordinal " + Ordinal +
                                     " is out of range");
    }

    public string Where => Mod.Id + ": " + Mod.Module.MethodKey(Handler);
}
