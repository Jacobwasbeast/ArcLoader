using System;
using System.Collections.Generic;

namespace Arc.Tests.Target;

public class Calculator
{
    public int Calls;

    public int Add(int a, int b)
    {
        ++Calls;
        return a + b;
    }

    public int Classify(int x)
    {
        if (x < 0)
            return -1;
        if (x == 0)
            return 0;
        return 1;
    }

    public int Sum(int n)
    {
        int s = 0;
        do
        {
            s += n;
            --n;
        } while (n > 0);
        return s;
    }

    public int Guarded(List<string> log)
    {
        try
        {
            log.Add("try");
            if (log.Count > 100)
                return 100;
            Helper.Note(log, "inside");
        }
        finally
        {
            log.Add("finally");
        }
        return log.Count;
    }

    public void Run(List<string> log)
    {
        log.Add("one");
        Helper.Note(log, "two");
        log.Add("three");
    }

    public int Expression()
    {
        return 10 + Helper.Value();
    }

    public int Absolute(int x)
    {
        return Math.Abs(x);
    }

    public string Describe(object o)
    {
        return o.ToString();
    }

    public string Name(DayOfWeek day)
    {
        return day.ToString();
    }

    public int Secret()
    {
        return 1;
    }

    public static string Shout(string s)
    {
        return s.ToUpperInvariant();
    }

    public int Thrower(int x)
    {
        if (x > 5)
            throw new InvalidOperationException("too big");
        return x;
    }
}
