using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace LibrarySelfTest;

internal static class CollectionCalls
{
    public static void Run()
    {
        Results.Add("List sort", () =>
        {
            var entries = new List<Entry> { new("b", 2), new("a", 1), new("c", 3) };
            entries.Sort();
            entries.Reverse();
            return string.Join(",", entries);
        });
        Results.Add("List sort by comparison", () =>
        {
            var words = new List<string> { "pear", "fig", "apple" };
            words.Sort((left, right) => left.Length - right.Length);
            return string.Join(",", words);
        });
        Results.Add("List edit", () =>
        {
            var numbers = new List<int> { 1, 2, 3, 4 };
            numbers.InsertRange(1, new[] { 8, 9 });
            numbers.RemoveAll(number => number % 2 == 0);
            numbers.RemoveAt(0);
            return string.Join(",", numbers) + numbers.BinarySearch(3);
        });
        Results.Add("Dictionary keys",
            () => new Dictionary<(int, int), string> { [(1, 2)] = "x" }[(1, 2)] +
                new Dictionary<Tier, int> { [Tier.High] = 5 }[Tier.High] +
                new Dictionary<Sample, int> { [new Sample(1, 2, 3)] = 6 }[new Sample(1, 2, 3)]);
        Results.Add("Dictionary missing key", () => new Dictionary<string, int>()["none"]);
        Results.Add("Dictionary edit while reading", () =>
        {
            var counts = new Dictionary<int, int> { [1] = 1, [2] = 2 };
            foreach (int key in counts.Keys)
            counts.Remove(key);
            return counts.Count;
        });
        Results.Add("HashSet operations", () =>
        {
            var set = new HashSet<int> { 1, 2, 3 };
            set.IntersectWith(new[] { 2, 3, 4 });
            set.UnionWith(new[] { 9 });
            return set.Count + "" + set.IsSupersetOf(new[] { 2, 9 });
        });
        Results.Add("SortedDictionary",
            () => string.Join(",", new SortedDictionary<string, int> { ["b"] = 1, ["a"] = 2 }));
        Results.Add("SortedSet range", () => string.Join(",", new SortedSet<int> { 5, 1, 3 }.GetViewBetween(2, 5)));
        Results.Add("PriorityQueue", () =>
        {
            var queue = new PriorityQueue<string, int>();
            queue.Enqueue("late", 5);
            queue.Enqueue("early", 1);
            return queue.Dequeue();
        });
        Results.Add("Queue and Stack",
            () => new Queue<int>(new[] { 1, 2 }).Dequeue() + new Stack<int>(new[] { 1, 2 }).Pop());
        Results.Add("LinkedList", () =>
        {
            var list = new LinkedList<int>(new[] { 1, 3 });
            list.AddAfter(list.First, 2);
            return string.Join(",", list);
        });
        Results.Add("BitArray", () =>
        {
            var bits = new BitArray(40);
            bits[33] = true;
            return bits.Not()[33] + "" + bits.Count;
        });
        Results.Add("ReadOnlyCollection", () => new ReadOnlyCollection<int>(new List<int> { 1, 2 })[1]);
        Results.Add("ConcurrentDictionary", () =>
        {
            var counts = new ConcurrentDictionary<string, int>();
            counts.AddOrUpdate("a", 1, (_, old) => old + 1);
            return counts.AddOrUpdate("a", 1, (_, old) => old + 1);
        });
        Results.Add("ConcurrentQueue", () =>
        {
            var queue = new ConcurrentQueue<int>(new[] { 4, 5 });
            queue.TryDequeue(out int value);
            return value;
        });
        Results.Add("Array helpers", () =>
        {
            var numbers = new[] { 3, 1, 2 };
            Array.Sort(numbers, (left, right) => right - left);
            Array.Resize(ref numbers, 4);
            return string.Join(",", numbers) + Array.IndexOf(numbers, 1) + Array.Exists(numbers, number => number > 2);
        });
        Results.Add("grid and jagged arrays", () =>
        {
            var grid = new int[2, 3];
            grid[1, 2] = 4;
            var rows = new[] { new[] { 1 }, new[] { 2, 3 } };
            return grid[1, 2] + grid.Length + rows[1][1];
        });
        Results.Add("index out of range", () => new[] { 1, 2 }[int.Parse("5")]);
    }
}
