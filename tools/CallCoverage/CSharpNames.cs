using System;
using System.Collections.Generic;
using System.Linq;

namespace CallCoverage;

internal static class CSharpNames
{
    private static readonly Dictionary<Type, string> s_keywords = new Dictionary<Type, string>
    {
        [typeof(bool)] = "bool",
        [typeof(byte)] = "byte",
        [typeof(sbyte)] = "sbyte",
        [typeof(char)] = "char",
        [typeof(short)] = "short",
        [typeof(ushort)] = "ushort",
        [typeof(int)] = "int",
        [typeof(uint)] = "uint",
        [typeof(long)] = "long",
        [typeof(ulong)] = "ulong",
        [typeof(nint)] = "nint",
        [typeof(nuint)] = "nuint",
        [typeof(float)] = "float",
        [typeof(double)] = "double",
        [typeof(decimal)] = "decimal",
        [typeof(string)] = "string",
        [typeof(object)] = "object",
        [typeof(void)] = "void"
    };

    public static string Of(Type type)
    {
        if (s_keywords.TryGetValue(type, out string keyword))
            return keyword;
        if (type.IsArray)
            return Of(type.GetElementType()) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        if (type.IsByRef)
            return Of(type.GetElementType());
        var arguments = new Queue<Type>(type.GetGenericArguments());
        string name = type.Namespace;
        foreach (Type part in Owners(type))
        {
            string[] pieces = part.Name.Split('`');
            name += "." + pieces[0];
            if (pieces.Length > 1)
                name += "<" + string.Join(", ",
                    Enumerable.Range(0, int.Parse(pieces[1])).Select(_ => Of(arguments.Dequeue()))) + ">";
        }

        return name;
    }

    private static IEnumerable<Type> Owners(Type type)
    {
        return type.DeclaringType == null ? new[] { type } : Owners(type.DeclaringType).Append(type);
    }
}
