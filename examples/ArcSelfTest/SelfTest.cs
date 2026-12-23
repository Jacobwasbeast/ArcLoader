using System;
using System.Collections.Generic;
using System.Text;
using Arc;
using ConsolesForever.Util.Math;

namespace ArcSelfTest;

public sealed class SelfTest : IModInitializer
{
    private static int sPassed;
    private static int sFailed;
    private static readonly StringBuilder sFailures = new StringBuilder();

    private static void Check(string name, bool ok)
    {
        if (ok)
        {
            ++sPassed;
            return;
        }

        ++sFailed;
        sFailures.Append(' ').Append(name);
        Log.Error("selftest", "FAIL " + name);
    }

    private static void Check(string name, long got, long want)
    {
        if (got != want)
            Log.Error("selftest", name + ": got " + got + ", want " + want);
        Check(name, got == want);
    }

    private static void Check(string name, string got, string want)
    {
        if (got != want)
            Log.Error("selftest", name + ": got \"" + got + "\", want \"" + want + "\"");
        Check(name, got == want);
    }

    public void OnInitialize()
    {
        Run("arithmetic", Arithmetic);
        Run("strings", Strings);
        Run("collections", Collections);
        Run("structs", Structs);
        Run("classes", Classes);
        Run("generics", Generics);
        Run("delegates", Delegates);
        Run("exceptions", Exceptions);
        Run("statics", Statics);
        Run("spans", Spans);
        Run("switches", Switches);
        Run("mixins", Mixins);
        string summary = "selftest " + (sFailed == 0 ? "PASS" : "FAIL") + " " + sPassed + "/" + (sPassed + sFailed);
        if (sFailed == 0)
            Log.Info("selftest", summary);
        else
            Log.Error("selftest", summary + ":" + sFailures);
    }

    private static void Run(string group, Action body)
    {
        try
        {
            body();
        }
        catch (Exception e)
        {
            Check(group + " threw " + e.GetType().Name + ": " + e.Message, false);
        }
    }

    private static void Arithmetic()
    {
        int a = 1234567, b = -89;
        Check("int div", a / b, -13871);
        Check("int rem", a % b, 48);
        uint ua = 0xF0000000u;
        Check("uint div", ua / 7u, 0x22492492u);
        Check("uint shr", ua >> 28, 15);
        Check("int shr", (int)ua >> 28, -1);
        long la = 0x123456789ABCDEFL, lb = -0x1234567L;
        Check("long mul", la * 3, 0x369D0369D0369CDL);
        Check("long div", la / lb, -4294967417L);
        Check("long div value", 1000000000000L / -7L, -142857142857L);
        Check("long rem value", 1000000000000L % -7L, 1L);
        ulong ul = 0xFFFFFFFFFFFFFFF0UL;
        Check("ulong div", (long)(ul / 3UL), 0x5555555555555550L);
        Check("long shl", 1L << 40, 0x10000000000L);
        Check("long shr", -0x10000000000L >> 36, -16L);
        Check("ulong shr", (long)(ul >> 60), 15L);
        double d = 2.75;
        Check("double to int", (int)(d * -3.0), -8);
        Check("double to long", (long)(d * 1e12), 2750000000000L);
        Check("long to double", (long)((double)123456789012L * 2.0), 246913578024L);
        Check("ulong to double", (long)((double)0x8000000000000000UL / 1024.0), 0x20000000000000L);
        float f = 1.5f;
        Check("float math", (int)(f * f * 100f), 225);
        Check("fmod", (int)(10.5 % 3.0 * 10), 15);
        Check("math sqrt", (int)(Math.Sqrt(2.0) * 1000000), 1414213);
        Check("math floor", (long)Math.Floor(-2.5), -3);
        Check("nan compare", double.NaN < 1.0 || double.NaN >= 1.0 ? 1 : 0, 0);
        bool threw = false;
        try
        {
            int big = int.MaxValue;
            checked
            {
                big += a;
            }
        }
        catch (OverflowException)
        {
            threw = true;
        }

        Check("checked overflow", threw);
        threw = false;
        try
        {
            int zero = a - a;
            Check("never", a / zero, 0);
        }
        catch (DivideByZeroException)
        {
            threw = true;
        }

        Check("divide by zero", threw);
        Check("byte wrap", (byte)(a & 0xFF) + 1, 0x88);
        int high = a - a + 0xF0;
        Check("sbyte sign", (sbyte)high, -16);
        Check("char", 'A' + 2, 67);
        Check("ushort", (ushort)(high - 0xF1), 65535);
    }

    private static void Strings()
    {
        string s = "Hello" + ", " + "world";
        Check("concat", s, "Hello, world");
        Check("length", s.Length, 12);
        Check("substring", s.Substring(7, 5), "world");
        Check("index", s.IndexOf("wor", StringComparison.Ordinal), 7);
        Check("upper", s.ToUpperInvariant(), "HELLO, WORLD");
        int n = 42;
        long big = -9000000000L;
        Check("interpolated", $"n={n} big={big} d={1.25}", "n=42 big=-9000000000 d=1.25");
        Check("join", string.Join("|", new[] { "a", "b", "c" }), "a|b|c");
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < 5; ++i)
            sb.Append(i).Append(',');
        Check("builder", sb.ToString(), "0,1,2,3,4,");
        Check("split", s.Split(',')[1].Trim(), "world");
        Check("replace", s.Replace('l', 'L'), "HeLLo, worLd");
        Check("parse", int.Parse("-12345"), -12345);
        Check("format", 255.ToString("X4"), "00FF");
        Check("equals", string.Equals("abc", new string(new[] { 'a', 'b', 'c' })));
        Check("hash stable", "abc".GetHashCode() == new string(new[] { 'a', 'b', 'c' }).GetHashCode());
    }

    private static void Collections()
    {
        List<int> list = new List<int>();
        for (int i = 10; i > 0; --i)
            list.Add(i * 3 % 7);
        list.Sort();
        Check("list sort", string.Join(",", list), "0,1,2,2,3,3,4,5,6,6");
        list.Sort((x, y) => y.CompareTo(x));
        Check("list sort desc", list[0] * 10 + list[9], 60);
        Dictionary<string, int> map = new Dictionary<string, int>();
        foreach (string w in "the quick brown fox jumps over the lazy dog the end".Split(' '))
        {
            map.TryGetValue(w, out int c);
            map[w] = c + 1;
        }

        Check("dictionary", map["the"], 3);
        Check("dictionary count", map.Count, 9);
        HashSet<long> set = new HashSet<long>();
        for (long i = 0; i < 100; ++i)
            set.Add(i * i % 17);
        Check("hashset", set.Count, 9);
        Queue<string> queue = new Queue<string>();
        queue.Enqueue("x");
        queue.Enqueue("y");
        Check("queue", queue.Dequeue() + queue.Peek(), "xy");
        int sum = 0;
        foreach (KeyValuePair<string, int> kv in map)
            sum += kv.Value;
        Check("enumerate", sum, 11);
        int[] array = { 5, 3, 9, 1 };
        Array.Sort(array);
        Check("array sort", array[0] * 1000 + array[1] * 100 + array[2] * 10 + array[3], 1359);
        Check("array copy", Copy(array)[3], 9);
        List<Point> points = new List<Point> { new Point(1, 2, 3), new Point(4, 5, 6) };
        points.Add(new Point(7, 8, 9));
        Check("struct list", points[2].X + points[1].Y + points[0].Z, 15);
        Check("struct list find", points.FindIndex(p => p.Y == 5), 1);
    }

    private static int[] Copy(int[] source)
    {
        int[] copy = new int[source.Length];
        Array.Copy(source, copy, source.Length);
        return copy;
    }

    private static void Structs()
    {
        Point p = new Point(3, 4, 5);
        Check("struct field", p.X + p.Y + p.Z, 12);
        Point q = Scale(p, 2);
        Check("struct return", q.Z, 10);
        Bump(ref p);
        Check("struct ref", p.X, 4);
        Big big = MakeBig(7);
        Check("big A", big.A, 7);
        Check("big B", big.B, 14);
        Check("big C", big.C, 21);
        Check("big D", (long)big.D, 28);
        Check("big struct", big.A + big.B + big.C + (long)big.D, 7 + 14 + 21 + 28);
        Check("long format", (big.C - 0x200000000L).ToString(), "-8589934571");
        IShape shape = p;
        Check("boxed interface", shape.Area(), 4 * 4);
        object boxed = p;
        Check("unbox", ((Point)boxed).Y, 4);
        Check("struct equals", p.Equals(new Point(4, 4, 5)));
        Check("struct tostring", p.ToString(), "(4,4,5)");
        int? maybe = null;
        Check("nullable", (maybe ?? 9) + (maybe.HasValue ? 1 : 0), 9);
        maybe = 5;
        Check("nullable value", maybe.Value, 5);
        (int, string) tuple = (3, "three");
        Check("tuple", tuple.Item2 + tuple.Item1, "three3");
    }

    private static Point Scale(Point p, int k)
    {
        return new Point(p.X * k, p.Y * k, p.Z * k);
    }

    private static void Bump(ref Point p)
    {
        p.X += 1;
    }

    private static Big MakeBig(int k)
    {
        Big b;
        b.A = k;
        b.B = k * 2;
        b.C = k * 3L;
        b.D = k * 4.0;
        return b;
    }

    private static void Classes()
    {
        Animal[] zoo = { new Dog("rex"), new Cat(), new Dog("fido") };
        StringBuilder sb = new StringBuilder();
        foreach (Animal a in zoo)
            sb.Append(a.Speak()).Append(';');
        Check("virtual", sb.ToString(), "rex says woof;meow;fido says woof;");
        Check("base call", zoo[1].Describe(), "animal:cat");
        Check("is", zoo[0] is Dog ? 1 : 0, 1);
        Check("as", zoo[1] as Dog == null ? 1 : 0, 1);
        INamed named = zoo[2] as INamed;
        Check("interface", named != null ? named.Name : "", "fido");
        Check("abstract count", Animal.Created, 3);
        Check("object equals", zoo[0].Equals(zoo[0]) && !zoo[0].Equals(zoo[2]));
        bool threw = false;
        try
        {
            Dog d = (Dog)zoo[1];
            Check("never cast", d == null);
        }
        catch (InvalidCastException)
        {
            threw = true;
        }

        Check("bad cast", threw);
    }

    private static void Generics()
    {
        Check("generic max", Max(3, 9), 9);
        Check("generic max string", Max("apple", "pear"), "pear");
        Box<string> box = new Box<string>("in");
        Check("generic class", box.Map(s => s + "side").Value, "inside");
        Box<Point> pbox = new Box<Point>(new Point(1, 1, 1));
        Check("generic struct", pbox.Map(p => Scale(p, 3)).Value.Z, 3);
        Pair<int, long> pair = new Pair<int, long>(4, 5L);
        Check("generic pair", pair.Swap().First, 5);
        List<Animal> animals = new List<Animal> { new Cat(), new Dog("a") };
        Check("interface arg", CountNamed(animals), 1);
        Check("default", Default<int>() + (Default<string>() == null ? 1 : 0), 1);
    }

    private static T Max<T>(T a, T b) where T : IComparable<T>
    {
        return a.CompareTo(b) >= 0 ? a : b;
    }

    private static T Default<T>()
    {
        return default;
    }

    private static int CountNamed(IEnumerable<Animal> items)
    {
        int n = 0;
        foreach (Animal o in items)
            if (o is INamed)
                ++n;
        return n;
    }

    private static void Delegates()
    {
        int captured = 10;
        Func<int, int> add = x => x + captured;
        captured = 20;
        Check("closure", add(1), 21);
        Action<StringBuilder> chain = sb => sb.Append('a');
        chain += sb => sb.Append('b');
        chain += Append3;
        StringBuilder text = new StringBuilder();
        chain(text);
        Check("multicast", text.ToString(), "ab3");
        Func<int, int, int> mul = Multiply;
        Check("static delegate", mul(6, 7), 42);
        Dog dog = new Dog("spot");
        Func<string> speak = dog.Speak;
        Check("instance delegate", speak(), "spot says woof");
        Counter counter = new Counter();
        counter.Changed += v => captured += v;
        counter.Add(5);
        counter.Add(7);
        Check("event", captured, 32);
        Comparison<int> backwards = (x, y) => y - x;
        Check("comparison", backwards(1, 2), 1);
    }

    private static void Append3(StringBuilder sb)
    {
        sb.Append(3);
    }

    private static int Multiply(int a, int b)
    {
        return a * b;
    }

    private static void Exceptions()
    {
        List<string> log = new List<string>();
        try
        {
            try
            {
                log.Add("try");
                throw new TestException(7);
            }
            finally
            {
                log.Add("finally");
            }
        }
        catch (TestException e) when (e.Code == 7)
        {
            log.Add("caught " + e.Code);
        }

        Check("try finally catch", string.Join(",", log), "try,finally,caught 7");
        Check("finally on return", FinallyReturn(log), 1);
        Check("finally ran", log[log.Count - 1], "return-finally");
        try
        {
            Rethrow();
        }
        catch (InvalidOperationException e)
        {
            log.Add(e.Message);
        }

        Check("rethrow", log[log.Count - 1], "inner");
        bool caught = false;
        try
        {
            int.Parse("not a number");
        }
        catch (FormatException)
        {
            caught = true;
        }

        Check("game throws", caught);
        caught = false;
        try
        {
            string none = null;
            Check("never null", none.Length, 0);
        }
        catch (NullReferenceException)
        {
            caught = true;
        }

        Check("null reference", caught);
        caught = false;
        try
        {
            int[] small = new int[2];
            int index = small.Length + 1;
            Check("never index", small[index], 0);
        }
        catch (IndexOutOfRangeException)
        {
            caught = true;
        }

        Check("index range", caught);
        Disposer disposer = new Disposer();
        using (disposer)
            disposer.Used = true;
        Check("using", disposer.Disposed && disposer.Used);
        Check("nested loops", NestedLeave(), 13);
    }

    private static int FinallyReturn(List<string> log)
    {
        try
        {
            return 1;
        }
        finally
        {
            log.Add("return-finally");
        }
    }

    private static void Rethrow()
    {
        try
        {
            throw new InvalidOperationException("inner");
        }
        catch (InvalidOperationException)
        {
            throw;
        }
    }

    private static int NestedLeave()
    {
        int total = 0;
        for (int i = 0; i < 4; ++i)
        {
            try
            {
                for (int j = 0; j < 4; ++j)
                {
                    if (j == 3)
                        break;
                    try
                    {
                        if (i == 2)
                            continue;
                        ++total;
                    }
                    finally
                    {
                        total += 0;
                    }
                }
            }
            finally
            {
                ++total;
            }
        }

        return total;
    }

    private static void Statics()
    {
        Check("static ctor", Registry.Names.Count, 2);
        Registry.Names.Add("three");
        Check("static field", Registry.Names[2], "three");
        Check("const", Registry.Limit, 64);
        Check("static readonly", Registry.Start.Length, 5);
    }

    private static unsafe void Spans()
    {
        Span<byte> bytes = stackalloc byte[16];
        for (int i = 0; i < bytes.Length; ++i)
            bytes[i] = (byte)(i * 3);
        int sum = 0;
        foreach (byte b in bytes)
            sum += b;
        Check("stackalloc span", sum, 360);
        int* raw = stackalloc int[4];
        raw[0] = 5;
        raw[3] = 9;
        Check("stackalloc pointer", raw[0] + raw[3], 14);
        ReadOnlySpan<char> chars = "abcdef".AsSpan(2, 3);
        Check("span slice", chars.ToString(), "cde");
        int[] array = { 1, 2, 3, 4, 5 };
        Span<int> middle = array.AsSpan(1, 3);
        middle.Reverse();
        Check("span over array", array[1] * 100 + array[2] * 10 + array[3], 432);
    }

    private static void Switches()
    {
        Check("string switch",
            Classify("pear") + Classify("apple") + Classify("kiwi") + Classify("fig") + Classify("x"),
            "fruit2fruit1fruit3fruit4none");
        int total = 0;
        for (int i = 0; i < 12; ++i)
        {
            switch (i)
            {
                case 0: total += 1; break;
                case 1:
                case 2: total += 10; break;
                case 5: total += 100; break;
                case 11: total += 1000; break;
                default: total += 10000; break;
            }
        }

        Check("int switch", total, 1121 + 70000);
        object o = 3L;
        string kind = o switch
        {
            int => "int",
            long l when l > 2 => "big long",
            long => "long",
            _ => "other",
        };
        Check("pattern switch", kind, "big long");
    }

    private static string Classify(string name)
    {
        switch (name)
        {
            case "apple": return "fruit1";
            case "pear": return "fruit2";
            case "kiwi": return "fruit3";
            case "fig": return "fruit4";
            case "plum": return "fruit5";
            case "date": return "fruit6";
            case "lime": return "fruit7";
            default: return "none";
        }
    }

    private static void Mixins()
    {
        MthMixin.Reset();
        Check("head cancel", (long)Mth.AsbMax(12345.0, 1.0), 777);
        Check("head pass", (long)Mth.AsbMax(-3.0, 2.0), 3);
        Check("head calls", MthMixin.HeadCalls, 2);
        Check("return calls", MthMixin.ReturnCalls, 1);
        double inv = Mth.FastInvSqrt(4.0);
        Check("redirect result", (long)(inv * 1000), 499);
        Check("redirect calls", MthMixin.RedirectCalls, 1);
        Check("invoke calls", MthMixin.InvokeCalls, 1);
        Check("tail calls", MthMixin.TailCalls, 1);
        Check("overwrite", (long)(Mth.ClampedLerp(10.0, 20.0, 0.25) * 100), 1250);
        Check("overwrite low", (long)Mth.ClampedLerp(10.0, 20.0, -1.0), 10);
        Check("overwrite calls", MthMixin.OverwriteCalls, 2);
    }
}
