using System.Collections.Generic;
using System.Text;
using Arc.Metadata;

namespace Arc.Mixin;

internal sealed class LocalArgument
{
    private const string AttributeName = "Arc.LocalAttribute";

    private readonly string _type;
    private readonly bool _byRef;
    private readonly int _ordinal;
    private readonly int _index;

    private LocalArgument(string type, bool byRef, AttributeArgs args)
    {
        _type = type;
        _byRef = byRef;
        _ordinal = args.Named.TryGetValue("Ordinal", out object ordinal) ? (int)ordinal : 0;
        _index = args.Named.TryGetValue("Index", out object index) ? (int)index : -1;
    }

    public static List<LocalArgument> ReadAll(Module module, uint handler)
    {
        List<LocalArgument> found = null;
        SigType[] taken = module.MethodSignature(handler).Params;
        for (int i = 0; i < taken.Length; ++i)
        {
            if (!TryFind(module, handler, i, out CustomAttr attribute))
            {
                if (found != null)
                    throw new WeaveException("put parameters marked [Local] after all others");
                continue;
            }

            bool byRef = taken[i].Kind == SigKind.ByRef;
            found ??= new List<LocalArgument>();
            found.Add(new LocalArgument((byRef ? taken[i].Inner : taken[i]).Describe(module), byRef,
                AttributeArgs.Read(module, attribute)));
        }

        return found;
    }

    private static bool TryFind(Module module, uint handler, int parameter, out CustomAttr found)
    {
        found = default;
        uint token = module.ParamToken(handler, parameter);
        if (token == 0)
            return false;
        foreach (CustomAttr attribute in module.AttributesOf(token))
        {
            if (module.AttributeTypeName(attribute) != AttributeName)
                continue;
            found = attribute;
            return true;
        }

        return false;
    }

    public Instr Load(Module game, List<SigType> locals, int count)
    {
        return Instr.Int(_byRef ? OpCodes.Ldloca : OpCodes.Ldloc, Resolve(game, locals, count));
    }

    private int Resolve(Module game, List<SigType> locals, int count)
    {
        if (_index >= 0)
        {
            if (_index < count && locals[_index].Describe(game) == _type)
                return _index;
            throw new WeaveException("local " + _index + " is not a " + _type + Describe(game, locals, count));
        }

        int left = _ordinal;
        for (int i = 0; i < count; ++i)
            if (locals[i].Describe(game) == _type && left-- == 0)
                return i;
        throw new WeaveException("there is no " + _type + " local with ordinal " + _ordinal +
                                 Describe(game, locals, count));
    }

    private static string Describe(Module game, List<SigType> locals, int count)
    {
        if (count == 0)
            return "; the method has no locals";
        StringBuilder text = new StringBuilder("; the method has ");
        for (int i = 0; i < count; ++i)
            text.Append(i == 0 ? "" : ", ").Append(i).Append(' ').Append(locals[i].Describe(game));
        return text.ToString();
    }
}
