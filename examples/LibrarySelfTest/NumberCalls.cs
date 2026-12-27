using System;
using System.Globalization;
using System.Numerics;

namespace LibrarySelfTest;

internal static class NumberCalls
{
    public static void Run()
    {
        Results.Add("Math rounding",
            () => Math.Round(2.5) + Math.Round(3.5) + Math.Round(2.5, MidpointRounding.AwayFromZero) +
                Math.Truncate(-1.7));
        Results.Add("Math trigonometry", () => Results.Round(Math.Sin(1) + Math.Cos(2) + Math.Atan2(1, 2)));
        Results.Add("MathF trigonometry", () => Results.Round(MathF.Sin(1) + MathF.Cos(2) + MathF.Tan(0.5f)));
        Results.Add("Math powers", () => Results.Round(Math.Pow(2, 0.5) + Math.Exp(1) + Math.Log(10) + Math.Cbrt(27)));
        Results.Add("Math clamp", () => Math.Clamp(15, 0, 10) + Math.Max(-1, -2) + Math.Sign(-3.5));
        Results.Add("Math big multiply",
            () => Math.BigMul(int.MaxValue, int.MaxValue) + Math.BigMul(ulong.MaxValue, 3UL, out _).ToString());
        Results.Add("Math divide remainder", () => Math.DivRem(-7, 2).ToString());
        Results.Add("FusedMultiplyAdd", () => Math.FusedMultiplyAdd(2, 3, 4));
        Results.Add("BitOperations",
            () => BitOperations.PopCount(255u) + BitOperations.LeadingZeroCount(1u) +
                BitOperations.TrailingZeroCount(8) + BitOperations.RotateLeft(1u, 31));
        Results.Add("long division", () => (long.MinValue / 3 % 1000) + (ulong.MaxValue / 7 % 1000).ToString());
        Results.Add("float to int limits", () => (int)Math.Clamp(1e20, int.MinValue, int.MaxValue) + (long)-2.9);
        Results.Add("unsigned from double", () => (ulong)1e19 + (uint)4e9);
        Results.Add("not a number",
            () => double.IsNaN(0.0 / double.Parse("0", CultureInfo.InvariantCulture)) + "" + (double.NaN < 1) +
                float.IsInfinity(1f / 0f));
        Results.Add("checked overflow", () => checked(int.Parse("2147483647") + 1));
        Results.Add("divide by zero", () => 1 / int.Parse("0"));
        Results.Add("decimal multiply and divide",
            () => Decimal("12345678901234.5678") * Decimal("98765.4321") / Decimal("7.7"));
        Results.Add("decimal remainder", () => Decimal("12345678901234567.891") % Decimal("98765432109.87"));
        Results.Add("decimal round", () => decimal.Round(Decimal("2.345"), 2) + decimal.Floor(Decimal("-2.5")));
        Results.Add("decimal large", () => Decimal("79228162514264337593") * Decimal("400000000.5") - Decimal("0.3"));
        Results.Add("decimal convert",
            () => (double)Decimal("1234567890123.25") + (long)Decimal("98765432109876.9") + (int)Decimal("-7.5"));
        Results.Add("decimal from double", () => (decimal)double.Parse("1234.5678", CultureInfo.InvariantCulture));
        Results.Add("decimal compare", () => Decimal("1.10") == Decimal("1.1") && Decimal("-3") < Decimal("2.5"));
        Results.Add("decimal hash", () => Decimal("1.10").GetHashCode() == Decimal("1.1").GetHashCode());
        Results.Add("Half", () => (float)((Half)1.5f + (Half)2));
        Results.Add("Int128", () => (Int128.MaxValue / 1000000007 % 1000003).ToString());
        Results.Add("generic math", () => int.CreateChecked(5L) + int.Max(3, 4));
        Results.Add("Random with seed", () =>
        {
            var random = new Random(12345);
            return random.Next(1000) + "," + random.Next(1000) + "," +
                random.NextDouble().ToString("F6", CultureInfo.InvariantCulture);
        });
        Results.Add("Random shuffle", () =>
        {
            var numbers = new[] { 1, 2, 3, 4, 5, 6 };
            new Random(7).Shuffle(numbers);
            return string.Join(",", numbers);
        });
    }

    private static decimal Decimal(string text)
    {
        return decimal.Parse(text, CultureInfo.InvariantCulture);
    }
}
