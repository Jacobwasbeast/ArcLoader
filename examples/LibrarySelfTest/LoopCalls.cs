using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LibrarySelfTest;

internal static class LoopCalls
{
    private static readonly int[] s_numbers = { 3, 1, 2 };

    public static void Run()
    {
        Results.Add("loop over a list", () =>
        {
            var text = new StringBuilder();
            foreach (int number in new List<int>(s_numbers))
                text.Append(number);
            foreach (string word in new List<string> { "a", "b" })
                text.Append(word);
            return text.ToString();
        });
        Results.Add("loop over a dictionary", () =>
        {
            var text = new StringBuilder();
            var names = new Dictionary<int, string> { [1] = "a", [2] = "b" };
            foreach ((int key, string value) in names)
                text.Append(key).Append(value);
            foreach (int key in names.Keys)
                text.Append(key);
            foreach (string value in names.Values)
                text.Append(value);
            return text.Append(names.Keys.Count).Append(names.Values.Count).Append(names.Keys.Contains(2)).ToString();
        });
        Results.Add("loop over a sorted dictionary", () =>
        {
            var text = new StringBuilder();
            var names = new SortedDictionary<string, int> { ["b"] = 1, ["a"] = 2 };
            foreach (KeyValuePair<string, int> pair in names)
                text.Append(pair.Key).Append(pair.Value);
            foreach (string key in names.Keys)
                text.Append(key);
            foreach (int value in names.Values)
                text.Append(value);
            return text.ToString();
        });
        Results.Add("loop over sets", () =>
        {
            var text = new StringBuilder();
            foreach (int number in new HashSet<int>(s_numbers))
                text.Append(number);
            foreach (int number in new SortedSet<int>(s_numbers))
                text.Append(number);
            return text.ToString();
        });
        Results.Add("loop over a queue, stack and linked list", () =>
        {
            var text = new StringBuilder();
            foreach (int number in new Queue<int>(s_numbers))
                text.Append(number);
            foreach (int number in new Stack<int>(s_numbers))
                text.Append(number);
            var linked = new LinkedList<int>(s_numbers);
            foreach (int number in linked)
                text.Append(number);
            for (LinkedListNode<int> node = linked.Last; node != null; node = node.Previous)
                text.Append(node.Value);
            return text.Append(linked.First?.Next?.Value).ToString();
        });
        Results.Add("loop over spans", () =>
        {
            int total = 0;
            foreach (int number in s_numbers.AsSpan())
                total += number;
            foreach (char letter in "ab".AsSpan())
                total += letter;
            return total;
        });
        Results.Add("loop over interfaces", () =>
        {
            var text = new StringBuilder();
            IEnumerable<int> numbers = s_numbers;
            foreach (int number in numbers)
                text.Append(number);
            foreach (int number in Doubled(numbers))
                text.Append(number);
            foreach (object number in (IEnumerable)new List<int>(s_numbers))
                text.Append(number);
            return text.ToString();
        });
        Results.Add("loop over concurrent collections", () =>
        {
            int total = 0;
            foreach (KeyValuePair<int, int> pair in new ConcurrentDictionary<int, int> { [1] = 2 })
                total += pair.Key + pair.Value;
            foreach (int number in new ConcurrentQueue<int>(s_numbers))
                total += number;
            return total;
        });
        Results.Add("loop over groups",
            () => string.Join(",",
                s_numbers.GroupBy(number => number % 2).Select(group => group.Key + ":" + group.Count())));
        Results.Add("loop by hand", () =>
        {
            var text = new StringBuilder();
            using IEnumerator<int> numbers = Doubled(s_numbers).GetEnumerator();
            while (numbers.MoveNext())
                text.Append(numbers.Current);
            return text.ToString();
        });
        Results.Add("arrays of arrays", () =>
        {
            Array cells = new int[2, 3];
            return cells.Rank + "" + cells.GetLength(1) + cells.Length + cells.GetUpperBound(0) +
                   s_numbers.Clone().Equals(s_numbers);
        });
    }

    private static IEnumerable<int> Doubled(IEnumerable<int> numbers)
    {
        foreach (int number in numbers)
            yield return number * 2;
    }
}
