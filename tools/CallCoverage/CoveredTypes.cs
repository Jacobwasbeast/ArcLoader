using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;

namespace CallCoverage;

internal static class CoveredTypes
{
    public static readonly CoveredType[] All =
    {
        new(typeof(string), "\"alpha beta\""), new(typeof(StringBuilder)), new(typeof(char)), new(typeof(bool)),
        new(typeof(byte)), new(typeof(sbyte)), new(typeof(short)), new(typeof(ushort)), new(typeof(int)),
        new(typeof(uint)), new(typeof(long)), new(typeof(ulong)), new(typeof(float)), new(typeof(double)),
        new(typeof(decimal)), new(typeof(Math)), new(typeof(MathF)), new(typeof(BitOperations)),
        new(typeof(Convert)), new(typeof(BinaryPrimitives)), new(typeof(Guid)), new(typeof(TimeSpan)),
        new(typeof(DateTime)), new(typeof(DateTimeOffset)), new(typeof(DateOnly)), new(typeof(TimeOnly)),
        new(typeof(Version)), new(typeof(Random)), new(typeof(Array)), new(typeof(Buffer)), new(typeof(Index)),
        new(typeof(Range)), new(typeof(int?)), new(typeof(KeyValuePair<int, string>)), new(typeof((int, string))),
        new(typeof((int, string, int))), new(typeof((int, int, int, int))), new(typeof(Tuple<int, string>)),
        new(typeof(Encoding)), new(typeof(Path)), new(typeof(StringComparer)), new(typeof(CultureInfo)),
        new(typeof(EqualityComparer<int>), "System.Collections.Generic.EqualityComparer<int>.Default"),
        new(typeof(Comparer<int>), "System.Collections.Generic.Comparer<int>.Default"), new(typeof(List<int>)),
        new(typeof(List<string>)), new(typeof(Dictionary<string, int>)), new(typeof(Dictionary<int, string>)),
        new(typeof(HashSet<int>)), new(typeof(HashSet<string>)), new(typeof(Queue<int>)),
        new(typeof(Queue<string>)), new(typeof(Stack<int>)), new(typeof(Stack<string>)),
        new(typeof(LinkedList<int>)), new(typeof(SortedSet<int>)), new(typeof(SortedDictionary<string, int>)),
        new(typeof(SortedList<string, int>)),
        new(typeof(PriorityQueue<string, int>),
            "new System.Collections.Generic.PriorityQueue<string, int>(new[] { (\"beta\", 3), (\"alpha\", 1) })"),
        new(typeof(ConcurrentDictionary<string, int>)), new(typeof(ConcurrentQueue<int>)),
        new(typeof(ConcurrentStack<int>)), new(typeof(ReadOnlyCollection<int>)),
        new(typeof(ICollection<int>),
            "(System.Collections.Generic.ICollection<int>)new System.Collections.Generic.List<int> { 3, 1 }"),
        new(typeof(IList<int>),
            "(System.Collections.Generic.IList<int>)new System.Collections.Generic.List<int> { 3, 1 }"),
        new(typeof(IDictionary<string, int>),
            "(System.Collections.Generic.IDictionary<string, int>)new System.Collections.Generic.Dictionary<string, int> { [\"beta\"] = 3 }"),
        new(typeof(IReadOnlyCollection<int>)), new(typeof(IReadOnlyList<int>)),
        new(typeof(IReadOnlyDictionary<string, int>)),
        new(typeof(ISet<int>),
            "(System.Collections.Generic.ISet<int>)new System.Collections.Generic.HashSet<int> { 3, 1 }"),
        new(typeof(Enumerable)), new(typeof(MemoryExtensions)), new(typeof(Span<int>)), new(typeof(Span<byte>)),
        new(typeof(ReadOnlySpan<int>)), new(typeof(ReadOnlySpan<char>)), new(typeof(Memory<int>)),
        new(typeof(ReadOnlyMemory<int>)), new(typeof(ArraySegment<int>)), new(typeof(MemoryStream)),
        new(typeof(BinaryReader)), new(typeof(BinaryWriter)), new(typeof(StringReader)), new(typeof(StringWriter)),
        new(typeof(Interlocked)), new(typeof(Volatile)), new(typeof(CancellationTokenSource)),
        new(typeof(Lazy<int>), "new System.Lazy<int>(() => 3)"), new(typeof(Vector2)), new(typeof(Vector3)),
        new(typeof(Vector4)), new(typeof(Quaternion)), new(typeof(Plane)), new(typeof(Matrix3x2)),
        new(typeof(Matrix4x4)), new(typeof(Exception), "new System.Exception(\"beta\")"),
        new(typeof(ArgumentException), "new System.ArgumentException(\"beta\")"),
        new(typeof(ArgumentNullException), "new System.ArgumentNullException(\"beta\")"),
        new(typeof(ArgumentOutOfRangeException), "new System.ArgumentOutOfRangeException(\"beta\")"),
        new(typeof(InvalidOperationException), "new System.InvalidOperationException(\"beta\")"),
        new(typeof(NotSupportedException), "new System.NotSupportedException(\"beta\")"),
        new(typeof(IOException), "new System.IO.IOException(\"beta\")"),
        new(typeof(InvalidDataException), "new System.IO.InvalidDataException(\"beta\")")
    };
}
