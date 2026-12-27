using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LibrarySelfTest;

internal static class SystemCalls
{
    private static event Action<int> s_changed;

    public static void Run()
    {
        Results.Add("array copies", () =>
        {
            var from = new[] { 1, 2, 3, 4 };
            var to = new int[6];
            Array.Copy(from, to, 2);
            Array.Copy(from, 2, to, 3, 2);
            string text = string.Join(",", to);
            Array.Clear(to, 0, 1);
            from.CopyTo(to, 2);
            text += "|" + string.Join(",", to);
            Array.Clear(to);
            return text + "|" + string.Join(",", to);
        });
        Results.Add("array copy of texts", () =>
        {
            var from = new[] { "a", "b", "c" };
            var to = new object[4];
            Array.Copy(from, 1, to, 0, 2);
            from.CopyTo(to, 1);
            return string.Join(",", to);
        });
        Results.Add("bits of numbers", () => BitConverter.DoubleToInt64Bits(-2.5) + "," +
                                             BitConverter.Int64BitsToDouble(4609434218613702656) + "," +
                                             BitConverter.SingleToInt32Bits(1.5f) + "," +
                                             BitConverter.Int32BitsToSingle(1075838976));
        Results.Add("event listeners", Listeners);
        Results.Add("delegate details", () =>
        {
            Action first = Nothing, second = Nothing, other = () => { };
            Func<int> length = "abcd".GetHashCode;
            return (first == second) + "," + (first != other) + "," + (length.Target is string) + "," +
                   (Delegate.Remove(first, second) == null) + "," +
                   ReferenceEquals(Delegate.Remove(first, other), first);
        });
        Results.Add("comparable value", () => Compare(3, 5) + "," + Compare("b", "a") + "," + Equals(3, 3) +
                                              Equals(null, "a"));
        Results.Add("dictionary helpers", () =>
        {
            var scores = new Dictionary<string, int> { ["a"] = 1 };
            IReadOnlyDictionary<string, int> view = scores;
            return view.GetValueOrDefault("a") + "," + view.GetValueOrDefault("b") + "," +
                   CollectionExtensions.TryAdd(scores, "a", 5) + CollectionExtensions.TryAdd(scores, "b", 5) +
                   scores.Count + new HashSet<object>(ReferenceEqualityComparer.Instance) { "a", "a" }.Count;
        });
        Results.Add("error texts", () => new FormatException("a", new FormatException("b")).InnerException.Message +
                                         new FileNotFoundException("c").Message +
                                         new IndexOutOfRangeException("d").Message +
                                         new ObjectDisposedException("e").ObjectName);
        Results.Add("empty object", () => ((Entry)RuntimeHelpers.GetUninitializedObject(typeof(Entry))).Score);
        Results.Add("references into arrays", () =>
        {
            var numbers = new[] { 3, 4 };
            ref int first = ref MemoryMarshal.GetArrayDataReference(numbers);
            first = 9;
            Span<int> all = GC.AllocateArray<int>(2, true);
            MemoryMarshal.Cast<uint, int>(new uint[] { 7, 8 }.AsSpan()).CopyTo(all);
            ReadOnlySpan<char> letters = "xyz";
            return numbers[0] + Unsafe.Add(ref first, 1) + "," + all[1] + letters[2];
        });
        Results.Add("native text", () =>
        {
            IntPtr text = Marshal.StringToHGlobalAnsi("hello");
            string read = Marshal.PtrToStringAnsi(text);
            Marshal.FreeHGlobal(text);
            return read;
        });
        Results.Add("stopwatch", () =>
        {
            var watch = Stopwatch.StartNew();
            Thread.Sleep(30);
            return watch.ElapsedMilliseconds is >= 25 and < 2000;
        });
        Results.Add("missing setting", () => Environment.GetEnvironmentVariable("ARC_NOT_SET") == null);
        Results.Add("lock statement", () => Count(new object()));
        Results.Add("Lock", CountWithLock);
        Results.Add("Monitor wait", WaitForPulse);
        Results.Add("thread details", () =>
        {
            var ran = new ManualResetEventSlim();
            var thread = new Thread(ran.Set) { Name = "librarytest", IsBackground = true };
            string details = thread.Name + thread.IsBackground;
            thread.Start();
            ran.Wait();
            thread.Join();
            return details;
        });
        Results.Add("semaphore and completion", () =>
        {
            var gate = new SemaphoreSlim(0);
            var answer = new TaskCompletionSource<int>();
            Task.Run(() =>
            {
                gate.Wait();
                answer.SetResult(12);
            });
            gate.Release();
            return answer.Task.Result;
        });
    }

    private static object Listeners()
    {
        int total = 0;
        Action<int> first = number => total += number;
        Action<int> second = number => total += number * 10;
        s_changed += first;
        s_changed += second;
        s_changed(1);
        s_changed -= first;
        s_changed(1);
        s_changed -= second;
        return total + "," + (s_changed == null);
    }

    private static int Compare<T>(T first, T second) where T : IComparable<T>
    {
        return Math.Sign(first.CompareTo(second));
    }

    private static void Nothing()
    {
    }

    private static object Count(object gate)
    {
        int total = 0;
        Parallel(() =>
        {
            for (int i = 0; i < 2000; ++i)
                lock (gate)
                    ++total;
        });
        return total;
    }

    private static object CountWithLock()
    {
        var gate = new Lock();
        int total = 0;
        Parallel(() =>
        {
            for (int i = 0; i < 2000; ++i)
                lock (gate)
                    ++total;
        });
        return total;
    }

    private static void Parallel(Action work)
    {
        Task.WaitAll(Task.Run(work), Task.Run(work), Task.Run(work));
    }

    private static object WaitForPulse()
    {
        var gate = new object();
        bool ready = false;
        lock (gate)
        {
            Task.Run(() =>
            {
                lock (gate)
                {
                    ready = true;
                    Monitor.PulseAll(gate);
                }
            });
            while (!ready)
                Monitor.Wait(gate);
        }

        return ready;
    }
}
