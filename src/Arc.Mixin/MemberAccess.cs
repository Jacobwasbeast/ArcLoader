using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Arc.Metadata;
using FieldAttributes = System.Reflection.FieldAttributes;
using MethodAttributes = System.Reflection.MethodAttributes;

namespace Arc.Mixin;

internal sealed class MemberAccess
{
    private const string AttributeName = "System.Runtime.CompilerServices.UnsafeAccessorAttribute";
    private readonly Module _mod;
    private readonly Importer _target;
    private readonly Importer _output;

    private MemberAccess(Module mod, Importer target, bool bundled)
    {
        _mod = mod;
        _target = target;
        _output = bundled ? new Importer(mod) : null;
    }

    public static bool Bind(ModSource source, Importer target, bool bundled, List<string> errors)
    {
        Module mod = source.Module;
        if (mod.AssemblyName == target.Target.AssemblyName || !mod.ReferencesMember(AttributeName, ".ctor"))
            return false;

        MemberAccess binder = new MemberAccess(mod, target, bundled);
        bool changed = false;
        int count = mod.Image.RowCount(TableId.MethodDef);
        for (uint row = 1; row <= count; ++row)
            foreach (CustomAttr attr in mod.AttributesOf(Token.Make(TableId.MethodDef, row)))
            {
                if (mod.AttributeTypeName(attr) != AttributeName)
                    continue;
                try
                {
                    changed |= binder.BindMember(row, AttributeArgs.Read(mod, attr));
                }
                catch (WeaveException error)
                {
                    errors.Add(source.Id + ": " + mod.MethodKey(row) + ": " + error.Message);
                }
            }
        return changed;
    }

    private bool BindMember(uint row, AttributeArgs args)
    {
        if (args.Fixed.Count != 1 || !(args.Fixed[0] is int))
            throw new WeaveException("invalid UnsafeAccessor declaration");
        UnsafeAccessorKind kind = (UnsafeAccessorKind)(int)args.Fixed[0];
        if (kind < UnsafeAccessorKind.Constructor || kind > UnsafeAccessorKind.StaticField)
            throw new WeaveException("unknown UnsafeAccessor kind");
        bool constructor = kind == UnsafeAccessorKind.Constructor;
        bool field = kind == UnsafeAccessorKind.Field || kind == UnsafeAccessorKind.StaticField;
        bool isStatic = kind == UnsafeAccessorKind.StaticField || kind == UnsafeAccessorKind.StaticMethod;
        MethodSig signature = _mod.MethodSignature(row);
        if (!constructor && signature.Params.Length == 0)
            throw new WeaveException("accessor needs the declaring type as its first parameter");
        SigType receiver = constructor ? signature.Return : signature.Params[0];
        SigType owner = receiver.Kind == SigKind.ByRef ? receiver.Inner : receiver;
        if (owner.Kind != SigKind.Class && owner.Kind != SigKind.ValueType)
            return false;
        if (!_target.IsTarget(_mod.ScopeOf(owner.Token)))
            return false;
        if (signature.HasThis || signature.IsGeneric || _mod.Image.Row(TableId.MethodDef, row)[0] != 0)
            throw new WeaveException("use a non-generic static extern accessor");
        bool byReference = !constructor && !isStatic && owner.Kind == SigKind.ValueType;
        if (byReference != (receiver.Kind == SigKind.ByRef))
            throw new WeaveException("only a struct instance receiver uses ref");
        string name = _mod.MethodName(row);
        if (args.Named.TryGetValue("Name", out object value) && value is string memberName)
        {
            if (constructor)
                throw new WeaveException("a constructor accessor uses the return type to select its target");
            name = memberName;
        }

        if (name == ".ctor" || name == ".cctor")
            throw new WeaveException("use UnsafeAccessorKind.Constructor to create an instance");
        if (constructor)
            name = ".ctor";
        string typeName = _mod.TypeName(owner.Token);
        TypeInfo type = _target.Target.FindType(typeName);
        if (type == null)
            throw new WeaveException("missing declaring type " + typeName);
        ByteBuffer reference = new ByteBuffer();
        ushort operation = field
            ? ResolveField(type, name, isStatic, signature, reference)
            : ResolveMethod(type, name, isStatic, constructor, signature, reference);
        if (_output == null)
            return false;

        uint member = _output.MemberRef(owner.Token, name, reference.ToArray());
        MethodBody body = new MethodBody { MaxStack = System.Math.Max(1, signature.Params.Length) };
        for (int i = isStatic ? 1 : 0; i < signature.Params.Length; ++i)
            body.Code.Add(Instr.Int(OpCodes.Ldarg, i));
        body.Code.Add(Instr.Tok(operation, member));
        body.Code.Add(Instr.Op(OpCodes.Ret));
        _mod.Image.SetBody(row, body.Encode());
        return true;
    }

    private ushort ResolveField(TypeInfo type, string name, bool isStatic, MethodSig signature, ByteBuffer reference)
    {
        if (signature.Params.Length != 1 || signature.Return.Kind != SigKind.ByRef)
            throw new WeaveException("field accessors take only the declaring type and return a reference");
        Module game = _target.Target;
        for (uint i = type.FieldStart; i < type.FieldEnd; ++i)
        {
            if (game.FieldName(i) != name)
                continue;
            FieldAttributes flags = (FieldAttributes)game.Image.Row(TableId.Field, i)[0];
            if (((flags & FieldAttributes.Static) != 0) != isStatic || (flags & FieldAttributes.Literal) != 0 ||
                !Matches(signature.Return.Inner, game.FieldType(i)))
                continue;
            reference.U8(0x06);
            signature.Return.Inner.Write(reference, token => token);
            return isStatic ? OpCodes.Ldsflda : OpCodes.Ldflda;
        }

        throw new WeaveException("no matching " + (isStatic ? "static " : "") + "field " + type.FullName + "::" + name);
    }

    private ushort ResolveMethod(TypeInfo type, string name, bool isStatic, bool constructor, MethodSig signature,
        ByteBuffer reference)
    {
        Module game = _target.Target;
        int offset = constructor ? 0 : 1;
        SigType result = constructor ? SigType.Prim(0x01) : signature.Return;
        for (uint i = type.MethodStart; i < type.MethodEnd; ++i)
        {
            if (game.MethodName(i) != name)
                continue;
            MethodSig method = game.MethodSignature(i);
            if (method.IsGeneric || method.HasThis == isStatic || method.Params.Length != signature.Params.Length - offset ||
                !Matches(result, method.Return))
                continue;
            int index = 0;
            while (index < method.Params.Length && Matches(signature.Params[index + offset], method.Params[index]))
                ++index;
            if (index != method.Params.Length)
                continue;
            reference.U8(method.Convention);
            reference.Compressed((uint)method.Params.Length);
            result.Write(reference, token => token);
            for (int p = offset; p < signature.Params.Length; ++p)
                signature.Params[p].Write(reference, token => token);
            if (constructor)
                return OpCodes.Newobj;
            return ((MethodAttributes)game.MethodFlags(i) & MethodAttributes.Virtual) != 0 ? OpCodes.Callvirt : OpCodes.Call;
        }

        throw new WeaveException("no matching " + (isStatic ? "static " : "") + "method " + type.FullName + "::" + name);
    }

    private bool Matches(SigType declared, SigType actual)
    {
        if (declared.Kind != actual.Kind || declared.Element != actual.Element || declared.Mods != null || actual.Mods != null)
            return false;
        switch (declared.Kind)
        {
            case SigKind.Prim:
                return true;
            case SigKind.ByRef:
            case SigKind.SzArray:
            case SigKind.Ptr:
                return Matches(declared.Inner, actual.Inner);
            case SigKind.GenericInst:
                if (declared.Args.Length != actual.Args.Length)
                    return false;
                for (int i = 0; i < declared.Args.Length; ++i)
                    if (!Matches(declared.Args[i], actual.Args[i]))
                        return false;
                return Matches(declared.Inner, actual.Inner);
            case SigKind.Class:
            case SigKind.ValueType:
                string scope = _mod.ScopeOf(declared.Token);
                string other = _target.Target.ScopeOf(actual.Token);
                return (scope == other || (_target.IsTarget(scope) && _target.IsTarget(other))) &&
                       _mod.TypeName(declared.Token) == _target.Target.TypeName(actual.Token);
            default:
                return false;
        }
    }
}
