using System;
using System.Collections.Generic;
using System.Globalization;

namespace LibrarySelfTest;

internal static class TypeCalls
{
    public static void Run()
    {
        Results.Add("record text and equality",
            () => new Sample(1, 2, 3.5f) + "" + (new Entry("a", 1) == new Entry("a", 1)) +
                  (new Entry("a", 1) with { Score = 2 }));
        Results.Add("tuples", () => (1, "a") + "" + ((1, 2) == (1, 2)) + ((1, 2).CompareTo((1, 3))));
        Results.Add("type names", () => typeof(Entry).Name + typeof(List<int>).Name + new Sample().GetType().FullName);
        Results.Add("type tests",
            () => typeof(IComparable<Entry>).IsAssignableFrom(typeof(Entry)) + "" + typeof(Tier).IsEnum +
                  typeof(Sample).IsValueType);
        Results.Add("enum text", () => Tier.Mid.ToString());
        Results.Add("enum flags", () => (DayOfWeek.Monday | DayOfWeek.Tuesday).HasFlag(DayOfWeek.Monday));
        Results.Add("Activator", () => Activator.CreateInstance<List<int>>().Count);
        Results.Add("Lazy", () => new Lazy<int>(() => 5).Value);
        Results.Add("Lazy text",
            () => new Lazy<string>(() => "text").Value + new Lazy<byte[]>(() => new byte[3]).Value.Length);
        Results.Add("Nullable", () => ((int?)null).GetValueOrDefault(3) + (((int?)5).HasValue ? 1 : 0));
        Results.Add("interface of a number", () =>
        {
            object number = int.Parse("42");
            var convertible = (IConvertible)number;
            return convertible.ToDouble(null) + convertible.ToString(CultureInfo.InvariantCulture) +
                   Convert.ToInt64(number) + Convert.ToString((object)2.5, CultureInfo.InvariantCulture) +
                   Convert.ChangeType(true, typeof(string), CultureInfo.InvariantCulture);
        });
        Results.Add("generic interface method", () => Describe(new Sample(4, 5, 6)));
        Results.Add("events", () =>
        {
            int total = 0;
            Action<int> added = number => total += number;
            added += number => total += number * 10;
            added(2);
            return total;
        });
        Results.Add("nested exceptions", () =>
        {
            try
            {
                throw new InvalidOperationException("outer", new ArgumentException("inner"));
            }
            catch (InvalidOperationException error) when (error.InnerException is ArgumentException)
            {
                return error.Message + error.InnerException.Message;
            }
        });
        Results.Add("null reference", () => ((string)null).Length);
        Results.Add("invalid cast", () => (string)(object)5);
        Results.Add("pattern matching",
            () => new object[] { 1, "ab", null }[1] is string { Length: 2 } text ? text : "none");
        Results.Add("WeakReference", () =>
        {
            var kept = new object();
            bool alive = new WeakReference<object>(kept).TryGetTarget(out _);
            GC.KeepAlive(kept);
            return alive;
        });
    }

    private static string Describe<T>(T value) where T : struct, IDescriber
    {
        return value.Describe<long>() + value.Describe<string>();
    }
}
