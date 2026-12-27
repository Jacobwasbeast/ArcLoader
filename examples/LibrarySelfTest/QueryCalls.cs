using System.Collections.Generic;
using System.Linq;

namespace LibrarySelfTest;

internal static class QueryCalls
{
    public static void Run()
    {
        Results.Add("Where Select",
            () => string.Join(",", new[] { 1, 2, 3, 4 }.Where(number => number % 2 == 0)
                .Select(number => number * number)));
        Results.Add("OrderBy ThenBy",
            () => string.Join(",",
                new[] { new Entry("b", 1), new Entry("a", 1), new Entry("c", 0) }.OrderBy(entry => entry.Score)
                .ThenByDescending(entry => entry.Name).Select(entry => entry.Name)));
        Results.Add("GroupBy",
            () => string.Join(",", new[] { "a", "bb", "cc" }.GroupBy(word => word.Length).Select(group => group.Key +
                ":" + group.Count())));
        Results.Add("ToDictionary", () => new[] { "a", "bb" }.ToDictionary(word => word, word => word.Length)["bb"]);
        Results.Add("ToLookup", () => new[] { 1, 2, 3 }.ToLookup(number => number % 2)[1].Count());
        Results.Add("Join",
            () => new[] { 1, 2 }.Join(new[] { 2, 3 }, left => left, right => right, (left, right) => left * right)
                .Sum());
        Results.Add("Aggregate", () => new[] { 1, 2, 3, 4 }.Aggregate(1, (total, number) => total * number));
        Results.Add("numbers",
            () => new[] { 1, 2, 3 }.Sum() + new[] { 1.5, 2.5 }.Average() + new[] { 4f, 2f }.Min() +
                new[] { 1L, 9L }.Max());
        Results.Add("large sum", () => Enumerable.Range(0, 1000).Sum() + Enumerable.Range(0, 1000).Max());
        Results.Add("MinBy and MaxBy",
            () => new[] { new Entry("a", 3), new Entry("b", 1) }.MinBy(entry => entry.Score).Name);
        Results.Add("sets", () => new[] { 1, 2, 2 }.Distinct().Union(new[] { 5 }).Except(new[] { 1 }).Count());
        Results.Add("SelectMany", () => string.Concat(new[] { new[] { 1 }, new[] { 2, 3 } }.SelectMany(row => row)));
        Results.Add("Zip and Chunk",
            () => new[] { 1, 2, 3 }.Zip(new[] { 4, 5 }, (left, right) => left * right).Sum() +
                new[] { 1, 2, 3 }.Chunk(2).Count());
        Results.Add("Skip Take Reverse", () => string.Concat(new[] { 1, 2, 3, 4 }.Skip(1).Take(2).Reverse()));
        Results.Add("First without match", () => new List<int>().First());
        Results.Add("anonymous types",
            () => new[] { 1, 2 }.Select(number => new { number, twice = number * 2 }).Last().ToString());
        Results.Add("OfType and Cast", () => new object[] { 1, "a", 2 }.OfType<int>().Sum());
        Results.Add("All Any Contains",
            () => new[] { 1, 2 }.All(number => number > 0) + "" + new[] { 1 }.Any(number => number > 1) +
                new[] { 1, 2 }.Contains(2));
    }
}
