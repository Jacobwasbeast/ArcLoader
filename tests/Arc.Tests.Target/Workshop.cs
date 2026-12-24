using System;
using System.Collections.Generic;
using System.Text;

namespace Arc.Tests.Target;

public class Workshop
{
    public int Scale = 3;
    public int Made;

    public int Combine(int a, int b, int c)
    {
        ++Made;
        return a * 100 + b * 10 + c;
    }

    public int Order(int size, bool large)
    {
        return Combine(1, size, large ? 9 : 4) + 1000;
    }

    public int Twice(int x)
    {
        return Math.Max(x, 1) * 10 + Math.Max(x, 2);
    }

    public int Scaled(int x)
    {
        return x * Scale;
    }

    public int First(List<int> items)
    {
        return items[0] + 1;
    }

    public string Label()
    {
        return new StringBuilder("box").Append(5).ToString();
    }

    public string Constants()
    {
        long wide = 7;
        long huge = 5000000000;
        return "tag " + (Scale + 64) + " " + (Scale + wide) + " " + (Scale + huge) + " " + (Scale * 0.5f) + " " +
               (Scale * 0.25);
    }

    public int Loop(int count)
    {
        int total = 0;
        for (int i = 0; i < count; ++i)
            total += Combine(0, 0, i);
        return total;
    }

    public void Fill(List<string> log)
    {
        try
        {
            log.Add("start");
            Helper.Note(log, "work");
        }
        finally
        {
            log.Add("end");
        }
    }

    public bool Parse(string text)
    {
        return int.TryParse(text, out Made);
    }

    public int Count(Counter counter)
    {
        counter.Increment();
        return counter.Value;
    }

    public int Tally(List<int> items)
    {
        int total = 10;
        string label = "items";
        for (int i = 0; i < items.Count; ++i)
        {
            total = Combine(0, 0, items[i]) + total;
            label += items[i];
        }

        return total + label.Length;
    }

    public int Store(int amount)
    {
        Made = amount;
        return Made;
    }

    public int Stages(int x)
    {
        int first = Combine(0, 0, x);
        int second = Combine(0, 0, Math.Abs(x));
        Helper.Value();
        return first + second * 10 + Combine(0, 0, x) * 100;
    }

    public int Clamp(int value, int limit)
    {
        return value > limit ? limit : value;
    }
}
