using System;
using System.Collections.Generic;
using System.Reflection;
using Arc.Metadata;
using Module = Arc.Metadata.Module;
using TypeInfo = Arc.Metadata.TypeInfo;

namespace Arc.Host;

internal sealed class ApiSurface
{
    private readonly Module _module;
    private readonly Dictionary<uint, string> _members = new();

    private ApiSurface(Module module)
    {
        _module = module;
    }

    public static SortedSet<string> Read(string name, byte[] assembly)
    {
        Module module = new Module(Image.Read(name, assembly));
        ApiSurface surface = new ApiSurface(module);
        return surface.Signatures();
    }

    private bool Visible(TypeInfo type)
    {
        TypeAttributes access = (TypeAttributes)type.Flags & TypeAttributes.VisibilityMask;
        if (access is not (TypeAttributes.Public or TypeAttributes.NestedPublic or TypeAttributes.NestedFamily
            or TypeAttributes.NestedFamORAssem))
            return false;
        if (type.Outer != null && !Visible(type.Outer))
            return false;

        foreach (CustomAttr attribute in _module.AttributesOf(type.Token))
            if (_module.AttributeTypeName(attribute) == "Arc.MixinAttribute")
                return false;
        return true;
    }

    private SortedSet<string> Signatures()
    {
        SortedSet<string> signatures = new(StringComparer.Ordinal) { "assembly " + _module.AssemblyName };
        foreach (TypeInfo type in _module.Types)
        {
            if (!Visible(type))
                continue;
            _members.Add(type.Token, type.FullName);
            TypeAttributes flags = (TypeAttributes)type.Flags &
                                   (TypeAttributes.VisibilityMask | TypeAttributes.ClassSemanticsMask |
                                    TypeAttributes.Abstract | TypeAttributes.Sealed);
            string parent = Token.IsNil(type.Extends) ? "" : " : " + _module.TypeName(type.Extends);
            signatures.Add("type " + type.FullName + parent + " [" + flags + "]");
            AddMethods(type, signatures);
            AddFields(type, signatures);
        }

        AddInterfaces(signatures);
        AddConstraints(signatures);
        AddConstants(signatures);
        return signatures;
    }

    private void AddMethods(TypeInfo type, SortedSet<string> signatures)
    {
        for (uint row = type.MethodStart; row < type.MethodEnd; ++row)
        {
            MethodAttributes attributes = (MethodAttributes)_module.MethodFlags(row);
            MethodAttributes access = attributes & MethodAttributes.MemberAccessMask;
            if (access is not (MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem))
                continue;
            MethodSig method = _module.MethodSignature(row);
            string key = _module.MethodKey(row);
            if (method.IsGeneric)
                key += " arity " + method.GenericCount;
            _members.Add(Token.Make(TableId.MethodDef, row), key);
            AddParameters(row, key, signatures);
            MethodAttributes flags = attributes &
                                     (MethodAttributes.MemberAccessMask | MethodAttributes.Abstract |
                                      MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.Static);
            signatures.Add("method " + key + " -> " + method.Return.Describe(_module) + " [" + flags + "]");
        }
    }

    private void AddParameters(uint method, string key, SortedSet<string> signatures)
    {
        Image image = _module.Image;
        uint start = Token.Row(image.Row(TableId.MethodDef, method)[5]);
        uint end = method < image.RowCount(TableId.MethodDef)
            ? Token.Row(image.Row(TableId.MethodDef, method + 1)[5])
            : (uint)image.RowCount(TableId.Param) + 1;
        for (uint i = start; i < end; ++i)
        {
            uint[] row = image.Row(TableId.Param, i);
            if (row[1] == 0)
                continue;
            string parameter = key + " argument " + row[1] + " " + image.String(row[2]);
            _members.Add(Token.Make(TableId.Param, i), parameter);
            ParameterAttributes flags = (ParameterAttributes)row[0] &
                                        (ParameterAttributes.In | ParameterAttributes.Out | ParameterAttributes.Optional);
            signatures.Add("parameter " + parameter + " [" + flags + "]");
        }
    }

    private void AddFields(TypeInfo type, SortedSet<string> signatures)
    {
        for (uint row = type.FieldStart; row < type.FieldEnd; ++row)
        {
            FieldAttributes attributes = (FieldAttributes)_module.Image.Row(TableId.Field, row)[0];
            FieldAttributes access = attributes & FieldAttributes.FieldAccessMask;
            if (access is not (FieldAttributes.Public or FieldAttributes.Family or FieldAttributes.FamORAssem))
                continue;
            string key = type.FullName + "::" + _module.FieldName(row);
            _members.Add(Token.Make(TableId.Field, row), key);
            FieldAttributes flags = attributes &
                                    (FieldAttributes.FieldAccessMask | FieldAttributes.Literal |
                                     FieldAttributes.InitOnly | FieldAttributes.Static);
            signatures.Add("field " + key + " : " + _module.FieldType(row).Describe(_module) + " [" + flags + "]");
        }
    }

    private void AddInterfaces(SortedSet<string> signatures)
    {
        Image image = _module.Image;
        for (uint i = 1; i <= image.RowCount(TableId.InterfaceImpl); ++i)
        {
            uint[] row = image.Row(TableId.InterfaceImpl, i);
            if (_members.TryGetValue(row[0], out string owner))
                signatures.Add("implements " + owner + " : " + _module.TypeName(row[1]));
        }
    }

    private void AddConstraints(SortedSet<string> signatures)
    {
        Image image = _module.Image;
        for (uint i = 1; i <= image.RowCount(TableId.GenericParam); ++i)
        {
            uint[] row = image.Row(TableId.GenericParam, i);
            if (!_members.TryGetValue(row[2], out string owner))
                continue;
            string key = owner + " parameter " + row[0];
            _members.Add(Token.Make(TableId.GenericParam, i), key);
            signatures.Add("generic " + key + " [" + (GenericParameterAttributes)row[1] + "]");
        }

        for (uint i = 1; i <= image.RowCount(TableId.GenericParamConstraint); ++i)
        {
            uint[] row = image.Row(TableId.GenericParamConstraint, i);
            if (_members.TryGetValue(row[0], out string owner))
                signatures.Add("constraint " + owner + " : " + _module.TypeName(row[1]));
        }
    }

    private void AddConstants(SortedSet<string> signatures)
    {
        Image image = _module.Image;
        for (uint i = 1; i <= image.RowCount(TableId.Constant); ++i)
        {
            uint[] row = image.Row(TableId.Constant, i);
            if (!_members.TryGetValue(row[1], out string owner))
                continue;
            BlobReader value = image.Blob(row[2]);
            signatures.Add("constant " + owner + " = " + Convert.ToHexString(value.Data, value.At, value.End - value.At));
        }
    }
}
