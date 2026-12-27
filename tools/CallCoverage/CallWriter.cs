using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CallCoverage;

internal sealed class CallWriter
{
    private static readonly Type[] s_arguments = { typeof(int), typeof(string), typeof(DayOfWeek) };

    private static readonly string[] s_varying =
    {
        "get_Now", "get_UtcNow", "get_Today", "NewGuid", "CreateVersion7", "GetHashCode", "get_Shared",
        "GetRandomFileName", "GetTempFileName", "GetFullPath", "Shuffle"
    };

    private static readonly Dictionary<string, string> s_operators = new Dictionary<string, string>
    {
        ["op_Addition"] = "+",
        ["op_Subtraction"] = "-",
        ["op_Multiply"] = "*",
        ["op_Division"] = "/",
        ["op_Modulus"] = "%",
        ["op_Equality"] = "==",
        ["op_Inequality"] = "!=",
        ["op_LessThan"] = "<",
        ["op_LessThanOrEqual"] = "<=",
        ["op_GreaterThan"] = ">",
        ["op_GreaterThanOrEqual"] = ">=",
        ["op_UnaryNegation"] = "-",
        ["op_UnaryPlus"] = "+"
    };

    private readonly Type _type;
    private readonly string _create;

    public CallWriter(CoveredType covered)
    {
        _type = covered.Type;
        _create = covered.Create();
    }

    public IEnumerable<(string Name, string Code)> Write()
    {
        const BindingFlags declared = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance |
                                      BindingFlags.DeclaredOnly;
        foreach (ConstructorInfo constructor in _type.IsAbstract
                     ? Array.Empty<ConstructorInfo>()
                     : _type.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
            if (Write(constructor) is string code)
                yield return (Name(constructor), code);
        foreach (MethodInfo method in _type.GetMethods(declared))
            if (Close(method) is MethodInfo closed && Write(closed) is string code)
                yield return (Name(closed), code);
    }

    private static bool IsUsable(MethodBase method)
    {
        return method.GetCustomAttribute<ObsoleteAttribute>() == null &&
               !method.Name.EndsWith("Unsafe", StringComparison.Ordinal) &&
               !method.GetParameters().Any(parameter => parameter.ParameterType.IsPointer);
    }

    private static MethodInfo Close(MethodInfo method)
    {
        if (!IsUsable(method) || method.ReturnType.IsPointer ||
            method.ReturnType == typeof(System.Threading.Tasks.Task))
            return null;
        if (!method.IsGenericMethodDefinition)
            return method;
        foreach (Type argument in s_arguments)
        {
            try
            {
                return method.MakeGenericMethod(Enumerable.Repeat(argument, method.GetGenericArguments().Length)
                    .ToArray());
            }
            catch (ArgumentException)
            {
            }
        }

        return null;
    }

    private string Name(MethodBase method)
    {
        string arguments = method.IsGenericMethod
            ? "<" + string.Join(", ", method.GetGenericArguments().Select(CSharpNames.Of)) + ">"
            : "";
        string result = method.Name is "op_Implicit" or "op_Explicit"
            ? " to " + CSharpNames.Of(((MethodInfo)method).ReturnType)
            : "";
        return CSharpNames.Of(_type) + "." + method.Name + arguments + "(" +
               string.Join(", ", method.GetParameters().Select(parameter => CSharpNames.Of(parameter.ParameterType))) +
               ")" + result;
    }

    private string Write(MethodBase method)
    {
        if (!IsUsable(method))
            return null;
        var lines = new List<string>();
        var shown = new List<string>();
        string[] arguments = Arguments(method, lines, shown);
        bool instance = !method.IsStatic && method is MethodInfo;
        if (arguments == null || instance && _create == null)
            return null;
        if (instance)
            lines.Add("var target = " + _create + ";");
        string call = method is ConstructorInfo
            ? "new " + CSharpNames.Of(_type) + "(" + string.Join(", ", arguments) + ")"
            : Call((MethodInfo)method, instance ? "target" : CSharpNames.Of(_type), arguments);
        if (call == null)
            return null;
        Type returned = method is MethodInfo function ? function.ReturnType : _type;
        if (returned.IsByRef)
            returned = returned.GetElementType();
        if (returned == typeof(void) || method.Name.StartsWith("set_", StringComparison.Ordinal))
            lines.Add(call + ";");
        else
        {
            lines.Add("var result = " + call + ";");
            if (s_varying.Contains(method.Name) || returned == typeof(Random))
                return string.Join(" ", lines) + " return \"ran\";";
            shown.Insert(0, Show("result", returned));
        }

        if (instance && _type != typeof(string) && method.Name is not ("Dispose" or "DisposeAsync" or "Close"))
            shown.Add(Show("target", _type));
        return string.Join(" ", lines) + " return " +
               (shown.Count == 0 ? "\"ran\"" : string.Join(" + \"|\" + ", shown)) + ";";
    }

    private string[] Arguments(MethodBase method, List<string> lines, List<string> shown)
    {
        ParameterInfo[] parameters = method.GetParameters();
        var arguments = new string[parameters.Length];
        for (int i = 0; i < parameters.Length; ++i)
        {
            Type type = parameters[i].ParameterType;
            string sample = Samples.Of(parameters[i], _type);
            if (type.IsByRef && !parameters[i].IsOut)
                type = type.GetElementType();
            else if (parameters[i].IsOut)
            {
                arguments[i] = "out var out" + i;
                shown.Add(Show("out" + i, type.GetElementType()));
                continue;
            }

            if (sample == null)
                return null;
            string name = CSharpNames.Of(type);
            if (parameters[i].ParameterType.IsByRef || type == typeof(Span<char>) || type == typeof(Span<byte>) ||
                type.IsArray)
            {
                lines.Add(name + " in" + i + " = " + sample + ";");
                shown.Add(Show("in" + i, type));
                arguments[i] = (!parameters[i].ParameterType.IsByRef ? "" : parameters[i].IsIn ? "in " : "ref ") +
                               "in" + i;
            }
            else
                arguments[i] = "(" + name + ")(" + sample + ")";
        }

        return arguments;
    }

    private static string Show(string value, Type type)
    {
        if (!type.IsByRefLike)
            return "Answers.Text(" + value + ")";
        return type.GetMethod("ToArray", Type.EmptyTypes) == null ? "\"ran\"" : "Answers.Text(" + value + ".ToArray())";
    }

    private static string Call(MethodInfo method, string target, string[] arguments)
    {
        string name = method.Name;
        if (name is "op_Implicit" or "op_Explicit")
            return "(" + CSharpNames.Of(method.ReturnType) + ")" + arguments[0];
        if (name.StartsWith("op_", StringComparison.Ordinal))
            return !s_operators.TryGetValue(name, out string sign) ? null
                : arguments.Length == 1 ? sign + arguments[0] : arguments[0] + " " + sign + " " + arguments[1];
        if (method.IsSpecialName && name.StartsWith("get_", StringComparison.Ordinal))
            return target + (arguments.Length == 0 ? "." + name[4..] : "[" + string.Join(", ", arguments) + "]");
        if (method.IsSpecialName && name.StartsWith("set_", StringComparison.Ordinal))
            return method.ReturnParameter.GetRequiredCustomModifiers().Length != 0
                ? null
                : target + (arguments.Length == 1 ? "." + name[4..] : "[" + string.Join(", ", arguments[..^1]) + "]") +
                  " = " + arguments[^1];
        string generic = method.IsGenericMethod
            ? "<" + string.Join(", ", method.GetGenericArguments().Select(CSharpNames.Of)) + ">"
            : "";
        return target + "." + name + generic + "(" + string.Join(", ", arguments) + ")";
    }
}
