using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

namespace CallCoverage;

internal static class Samples
{
    private const int LongEnough = 64;

    private static readonly Dictionary<Type, string> s_values = new Dictionary<Type, string>
    {
        [typeof(bool)] = "true",
        [typeof(char)] = "'e'",
        [typeof(string)] = "\"beta\"",
        [typeof(object)] = "(object)\"beta\"",
        [typeof(float)] = "1.5f",
        [typeof(double)] = "1.5",
        [typeof(decimal)] = "1.5m",
        [typeof(Half)] = "(System.Half)1.5f",
        [typeof(IFormatProvider)] = "System.Globalization.CultureInfo.InvariantCulture",
        [typeof(CultureInfo)] = "System.Globalization.CultureInfo.InvariantCulture",
        [typeof(NumberStyles)] = "System.Globalization.NumberStyles.Any",
        [typeof(StringComparison)] = "System.StringComparison.Ordinal",
        [typeof(StringComparer)] = "System.StringComparer.Ordinal",
        [typeof(CancellationToken)] = "default(System.Threading.CancellationToken)",
        [typeof(DateTime)] = "new System.DateTime(2020, 5, 17, 13, 45, 30)",
        [typeof(DateTimeOffset)] = "new System.DateTimeOffset(2020, 5, 17, 13, 45, 30, System.TimeSpan.Zero)",
        [typeof(DateOnly)] = "new System.DateOnly(2020, 5, 17)",
        [typeof(TimeOnly)] = "new System.TimeOnly(13, 45, 30)",
        [typeof(TimeSpan)] = "new System.TimeSpan(1, 2, 3)",
        [typeof(Guid)] = "new System.Guid(\"01234567-89ab-cdef-0123-456789abcdef\")",
        [typeof(Version)] = "new System.Version(1, 2, 3, 4)",
        [typeof(Encoding)] = "System.Text.Encoding.UTF8",
        [typeof(StringBuilder)] = "new System.Text.StringBuilder(\"alpha beta\")",
        [typeof(Stream)] =
            "new System.IO.MemoryStream(new byte[] { 2, 98, 101, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 })",
        [typeof(MemoryStream)] =
            "new System.IO.MemoryStream(new byte[] { 2, 98, 101, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 })",
        [typeof(TextReader)] = "new System.IO.StringReader(\"alpha\\nbeta\")",
        [typeof(StringReader)] = "new System.IO.StringReader(\"alpha\\nbeta\")",
        [typeof(TextWriter)] = "new System.IO.StringWriter()",
        [typeof(StringWriter)] = "new System.IO.StringWriter()",
        [typeof(BinaryReader)] =
            "new System.IO.BinaryReader(new System.IO.MemoryStream(new byte[] { 2, 98, 101, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 }))",
        [typeof(BinaryWriter)] = "new System.IO.BinaryWriter(new System.IO.MemoryStream())",
        [typeof(Index)] = "new System.Index(1)",
        [typeof(Range)] = "new System.Range(1, 3)",
        [typeof(Random)] = "new System.Random(5)",
        [typeof(Vector2)] = "new System.Numerics.Vector2(1.5f, 2.5f)",
        [typeof(Vector3)] = "new System.Numerics.Vector3(1.5f, 2.5f, 3.5f)",
        [typeof(Vector4)] = "new System.Numerics.Vector4(1.5f, 2.5f, 3.5f, 4.5f)",
        [typeof(Quaternion)] = "new System.Numerics.Quaternion(0.5f, 0.5f, 0.5f, 0.5f)",
        [typeof(Plane)] = "new System.Numerics.Plane(0f, 1f, 0f, 2f)",
        [typeof(Matrix3x2)] = "System.Numerics.Matrix3x2.CreateScale(2f, 3f)",
        [typeof(Matrix4x4)] = "System.Numerics.Matrix4x4.CreateScale(2f, 3f, 4f)",
        [typeof(CancellationTokenSource)] = "new System.Threading.CancellationTokenSource()"
    };

    private static readonly Dictionary<Type, string> s_texts = new Dictionary<Type, string>
    {
        [typeof(bool)] = "true",
        [typeof(char)] = "e",
        [typeof(Guid)] = "01234567-89ab-cdef-0123-456789abcdef",
        [typeof(TimeSpan)] = "01:02:03",
        [typeof(Version)] = "1.2.3.4",
        [typeof(DateTime)] = "2020-05-17T13:45:30",
        [typeof(DateTimeOffset)] = "2020-05-17T13:45:30",
        [typeof(DateOnly)] = "2020-05-17",
        [typeof(TimeOnly)] = "13:45:30"
    };

    private static readonly Dictionary<Type, string> s_formats = new Dictionary<Type, string>
    {
        [typeof(Guid)] = "D",
        [typeof(TimeSpan)] = "c",
        [typeof(DateTime)] = "yyyy-MM-ddTHH:mm:ss",
        [typeof(DateTimeOffset)] = "yyyy-MM-ddTHH:mm:ss",
        [typeof(DateOnly)] = "yyyy-MM-dd",
        [typeof(TimeOnly)] = "HH:mm:ss"
    };

    private static readonly Dictionary<string, int> s_numbers = new Dictionary<string, int>
    {
        ["totalWidth"] = 6,
        ["capacity"] = 8,
        ["toBase"] = 16,
        ["fromBase"] = 16,
        ["maxCapacity"] = 100,
        ["startIndex"] = 1,
        ["index"] = 1,
        ["count"] = 1,
        ["length"] = 1,
        ["start"] = 1,
        ["offset"] = 1,
        ["arrayIndex"] = 0,
        ["sourceIndex"] = 1,
        ["destinationIndex"] = 1,
        ["decimals"] = 2,
        ["digits"] = 2
    };

    public static string Of(ParameterInfo parameter, Type owner)
    {
        Type type = parameter.ParameterType.IsByRef
            ? parameter.ParameterType.GetElementType()
            : parameter.ParameterType;
        string method = parameter.Member.Name;
        string text = Text(parameter.Name, method, owner);
        if (type == typeof(object) && method == "CompareTo")
            return Of(owner);
        if (method == "Add" && parameter.Name == "key")
            return type == typeof(int) ? "7" : "\"gamma\"";
        if (method == "CopyTo" && type == typeof(int))
            return "0";
        if (method == "set_Capacity")
            return LongEnough.ToString(CultureInfo.InvariantCulture);
        if (type == typeof(TimeSpan) && owner == typeof(DateTimeOffset) && parameter.Name == "offset")
            return "new System.TimeSpan(2, 0, 0)";
        if (parameter.Name == "farPlaneDistance" || parameter.Name == "zFarPlane")
            return "9f";
        if (text != null && type == typeof(object))
            return "(object)\"" + text + "\"";
        if (text != null && type == typeof(string[]))
            return "new[] { \"" + text + "\" }";
        if (text != null && type == typeof(string))
            return "\"" + text + "\"";
        if (text != null && type == typeof(ReadOnlySpan<char>))
            return "\"" + text + "\".AsSpan()";
        if (text != null && type == typeof(ReadOnlySpan<byte>))
            return "\"" + text + "\"u8";
        if (type == typeof(int) && s_numbers.TryGetValue(parameter.Name ?? "", out int number))
            return number.ToString(CultureInfo.InvariantCulture);
        if (type == typeof(Span<char>) || type == typeof(Span<byte>))
            return "new " + CSharpNames.Of(type.GetGenericArguments()[0]) + "[" + LongEnough + "]";
        return Of(type);
    }

    public static string Of(Type type)
    {
        if (s_values.TryGetValue(type, out string value))
            return value;
        if (type.IsEnum)
            return "default(" + CSharpNames.Of(type) + ")";
        if (type.IsPrimitive)
            return "(" + CSharpNames.Of(type) + ")3";
        if (type.IsArray)
            return type.GetArrayRank() == 1 ? Array(type.GetElementType()) : null;
        if (typeof(Delegate).IsAssignableFrom(type) && !type.IsAbstract)
            return Function(type);
        return type.IsGenericType ? Generic(type) : null;
    }

    private static string Text(string parameter, string method, Type owner)
    {
        if (parameter is "format" or "formats")
            return method is "Format" or "AppendFormat" ? "{0}" : s_formats.GetValueOrDefault(owner, "G");
        if (method.Contains("Parse") || method == ".ctor" && s_texts.ContainsKey(owner))
            return s_texts.GetValueOrDefault(owner, "3");
        if (method == "FromHexString")
            return "1f2e";
        if (method == "ToDateTime")
            return s_texts[typeof(DateTime)];
        return owner == typeof(Convert) && method.StartsWith("To", StringComparison.Ordinal) && method != "ToString"
            ? "3"
            : null;
    }

    private static string Array(Type element)
    {
        if (element == typeof(string))
            return "new[] { \"gamma\", \"alpha\", \"beta\" }";
        if (element == typeof(char))
            return "new[] { 'g', 'a', 'b', 'e' }";
        if (element == typeof(byte))
            return "new byte[] { 5, 3, 1, 4, 2, 9, 8, 7, 6, 5, 4, 3, 2, 1, 98, 97 }";
        if (element.IsPrimitive && element != typeof(bool) && element != typeof(nint) && element != typeof(nuint))
            return "new " + CSharpNames.Of(element) + "[] { 5, 3, 1, 4, 2, 9, 8, 7 }";
        if (element.IsGenericType && element.GetGenericArguments().Length == 2 &&
            Pairs(element.GetGenericArguments()) is var pairs)
            return "new " + CSharpNames.Of(element) + "[] { " + string.Join(", ", pairs.Select(pair =>
                "new " + CSharpNames.Of(element) + "(" + pair.Key + ", " + pair.Value + ")")) + " }";
        string item = Of(element);
        return item == null || element.IsByRefLike
            ? null
            : "new " + CSharpNames.Of(element) + "[] { " + item + ", " + item + " }";
    }

    private static string Function(Type type)
    {
        MethodInfo invoke = type.GetMethod("Invoke");
        ParameterInfo[] parameters = invoke.GetParameters();
        if (parameters.Any(parameter => parameter.ParameterType.IsByRef))
            return null;
        string names = string.Join(", ", parameters.Select((_, index) => "p" + index));
        string body = "{ }";
        if (invoke.ReturnType == typeof(bool) && parameters.Length > 0 && parameters[0].ParameterType == typeof(int))
            body = "p0 > 2";
        else if (invoke.ReturnType == typeof(int) && parameters.Length == 2 &&
                 parameters[0].ParameterType == typeof(int))
            body = "(int)p0 - 1";
        else if (invoke.ReturnType == typeof(int) && parameters.Length > 0 &&
                 parameters[0].ParameterType == typeof(int))
            body = "p0 * 2";
        else if (invoke.ReturnType != typeof(void))
            body = Of(invoke.ReturnType);
        return body == null ? null : "(" + CSharpNames.Of(type) + ")((" + names + ") => " + body + ")";
    }

    private static string Generic(Type type)
    {
        Type open = type.GetGenericTypeDefinition();
        Type[] arguments = type.GetGenericArguments();
        string name = CSharpNames.Of(type);
        if (open == typeof(ReadOnlySpan<>) || open == typeof(Span<>))
            return arguments[0] == typeof(char) && open == typeof(ReadOnlySpan<>) ? "\"beta\".AsSpan()"
                : Array(arguments[0]) is string span ? "new " + name + "(" + span + ")" : null;
        if (open == typeof(Memory<>) || open == typeof(ReadOnlyMemory<>) || open == typeof(ArraySegment<>))
            return Array(arguments[0]) is string memory ? "new " + name + "(" + memory + ")" : null;
        if (open == typeof(Nullable<>) || open == typeof(KeyValuePair<,>) || typeof(ITuple).IsAssignableFrom(open))
            return arguments.All(argument => Of(argument) != null)
                ? "new " + name + "(" + string.Join(", ", arguments.Select(Of)) + ")"
                : null;
        if (open == typeof(IComparer<>))
            return "System.Collections.Generic.Comparer<" + CSharpNames.Of(arguments[0]) + ">.Default";
        if (open == typeof(IEqualityComparer<>))
            return "System.Collections.Generic.EqualityComparer<" + CSharpNames.Of(arguments[0]) + ">.Default";
        if (type.IsInterface && arguments.Length == 1 && Array(arguments[0]) is string items &&
            type.IsAssignableFrom(arguments[0].MakeArrayType()))
            return "(" + name + ")" + items;
        if (arguments.Length == 2 && type.IsAssignableFrom(typeof(Dictionary<,>).MakeGenericType(arguments)))
            return Collection(typeof(Dictionary<,>).MakeGenericType(arguments));
        return null;
    }

    public static string Collection(Type type)
    {
        Type[] arguments = type.GetGenericArguments();
        string name = CSharpNames.Of(type);
        if (arguments.Length == 1)
            return Array(arguments[0]) is string items ? "new " + name + "(" + items + ")" : null;
        return "new " + name + " { " +
               string.Join(", ", Pairs(arguments).Select(pair => "[" + pair.Key + "] = " + pair.Value)) + " }";
    }

    private static IEnumerable<KeyValuePair<string, string>> Pairs(Type[] types)
    {
        string[] keys = Two(types[0]);
        string[] values = Two(types[1]);
        return keys.Zip(values, KeyValuePair.Create);
    }

    private static string[] Two(Type type)
    {
        return type == typeof(int) ? new[] { "3", "1" }
            : type == typeof(string) ? new[] { "\"beta\"", "\"alpha\"" }
            : new[] { Of(type), Of(type) };
    }
}
