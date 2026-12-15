using System.Numerics;
using Immutive.StructuralView.Formulas;
using static StructuralView.FormulaTests.Assertions;

namespace StructuralView.FormulaTests;

internal static class Arithmetic
{
    internal static void Verify()
    {
        Operators();
        Functions();
        Rounding();
        Errors();
        Limits();
    }

    private static T Calculate<T>(string text) where T : unmanaged, IFloatingPoint<T>
        => new Expression<T>(text, r => throw new FormulaException(Fault.UnknownField, r.Offset)).Evaluate([]);

    private static void Operators()
    {
        Check(Calculate<double>("1 + 3 * 4 - 6 / 2") == 10);
        Check(Calculate<decimal>("12 / 3 / 2") == 2);
        Check(Calculate<decimal>("-(1 - +3)*2") == 4);
        Check(Calculate<decimal>("clamp(-4, -3, 2) * abs(-4)") == -12m);
        // 符号、項の順序、優先順位を小さな入力の全組合せで直接計算と照合。
        for (int a = -3; a <= 3; a++)
        for (int b = -3; b <= 3; b++)
        for (int c = -3; c <= 3; c++)
        {
            string text = FormattableString.Invariant($"({a}+{b})*{c}-{a}*{b}+{c}");
            Check(Calculate<double>(text) == (a + b) * c - a * b + c);
            Check(Calculate<decimal>(text) == (a + b) * c - a * b + c);
        }
    }

    private static void Functions()
    {
        (string Formula, int Expected)[] common =
        [
            ("abs(-2)", 2), ("sign(-2)", -1), ("min(5, 9)", 5), ("max(9, 3)", 9),
            ("clamp(7, -1, 4)", 4), ("ROUND(2.5, 0)", 3), ("floor(-1.2)", -2),
            ("ceiling(1.2)", 2), ("truncate(-1.8)", -1)
        ];
        foreach (var (formula, expected) in common)
        {
            Check(Calculate<double>(formula) == expected);
            Check(Calculate<decimal>(formula) == expected);
        }

        (string Formula, double Expected)[] doubleOnly =
        [
            ("pow(3, 2)", 9), ("sqrt(25)", 5), ("cbrt(8)", 2), ("exp(1)", Math.E),
            ("log(2)", Math.Log(2)), ("log2(8)", 3), ("log10(100)", 2),
            ("sin(1)", Math.Sin(1)), ("cos(1)", Math.Cos(1)), ("tan(1)", Math.Tan(1)),
            ("asin(1)", Math.PI / 2), ("acos(0)", Math.PI / 2), ("atan(1)", Math.PI / 4),
            ("atan2(1, 0)", Math.PI / 2), ("sinh(1)", Math.Sinh(1)), ("cosh(1)", Math.Cosh(1)),
            ("tanh(1)", Math.Tanh(1)), ("asinh(1)", Math.Asinh(1)), ("acosh(2)", Math.Acosh(2)),
            ("atanh(.5)", Math.Atanh(.5))
        ];
        foreach (var (formula, expected) in doubleOnly)
        {
            Check(Math.Abs(Calculate<double>(formula) - expected) < 1e-12);
            Reject(Fault.Unsupported, () => Calculate<decimal>(formula));
        }
    }

    private static void Rounding()
    {
        // 1.125 は両方の型で厳密な中点。中点の両側と負数も確認する。
        (string Formula, decimal Expected)[] cases =
        [
            ("ROUND(2.5, 0)", 3), ("ROUND(-2.5, 0)", -3),
            ("round(1.125, 2)", 1.13m), ("round(-1.125, 2)", -1.13m),
            ("round(1.124, 2)", 1.12m), ("round(-1.124, 2)", -1.12m),
            ("round(1.126, 2)", 1.13m), ("round(-1.126, 2)", -1.13m)
        ];
        foreach (var (formula, expected) in cases)
        {
            Check(Calculate<double>(formula) == (double)expected);
            Check(Calculate<decimal>(formula) == expected);
        }
        Check(Calculate<decimal>("round(0.1 + 0.2 + 1.005, 2)") == 1.31m);
        Check(Calculate<decimal>("round(1.005, 2)") == 1.01m);
        // double と異なり、decimal の定数は記述した十進数を正確に表現できる必要がある。
        Check(Calculate<decimal>("79228162514264337593543950335.000") == decimal.MaxValue);
        Check(Calculate<decimal>("000.5000000000000000000000000000000000000000") == .5m);
        Check(Calculate<decimal>("round(.4999999999999999999999999999,0)") == 0m);
        Check(Calculate<decimal>("round(.5000000000000000000000000000,0)") == 1m);
        foreach (var literal in new[] { "0.49999999999999999999999999999", "0.00000000000000000000000000001",
                                       "7922816251426433759354395033.55" })
            Check(Reject(Fault.PrecisionLoss, () => Calculate<decimal>($"round({literal},0)")).Offset == 6);
        Reject(Fault.PrecisionLoss, () => Calculate<decimal>("round(2.5,0.00000000000000000000000000001)"));
        // double の丸めは 2 進表現の値に対する .NET の結果に合わせる。
        Check(Calculate<double>("round(1.005, 2)") == Math.Round(1.005, 2, MidpointRounding.AwayFromZero));
        Check(Calculate<double>("round(0.000000000000001, 15)") == 1e-15);
        Check(Calculate<decimal>("round(0.0000000000000000000000000001, 28)") == 1e-28m);
        Reject(Fault.Domain, () => Calculate<double>("round(1, 16)"));
        Reject(Fault.Domain, () => Calculate<decimal>("round(1, 29)"));
        foreach (var text in new[] { "round(1, -1)", "round(1, .1)" })
        {
            Reject(Fault.Domain, () => Calculate<double>(text));
            Reject(Fault.Domain, () => Calculate<decimal>(text));
        }
        foreach (var text in new[] { "round(-0, 0)", "round(-0.1, 0)" })
        {
            var binary = Calculate<double>(text);
            var money = Calculate<decimal>(text);
            Check(binary == 0 && double.IsNegative(binary));
            Check(money == 0 && decimal.IsNegative(money));
        }
        Check(!double.IsNegative(Calculate<double>("round(0.1, 0)")));
        Check(!decimal.IsNegative(Calculate<decimal>("round(0.1, 0)")));
    }

    private static void Errors()
    {
        Reject(Fault.Overflow, () => Calculate<decimal>("79228162514264337593543950335+1"));
        Reject(Fault.Overflow, () => Calculate<decimal>("79228162514264337593543950336"));
        Reject(Fault.Overflow, () => Calculate<double>("exp(1000)"));
        Reject(Fault.DivideByZero, () => Calculate<decimal>("1/0"));
        Reject(Fault.DivideByZero, () => Calculate<double>("2 / (-0)"));
        Reject(Fault.DivideByZero, () => Calculate<decimal>("2 / round(-0.1, 0)"));
        var expression = new Expression<double>("1 + [value]", _ => 0);
        Check(Reject(Fault.Missing, () => expression.Evaluate([])).Offset == 4);
        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            Check(Reject(Fault.NonFinite, () => expression.Evaluate([value])).Offset == 4);
        foreach (var bad in new[] { "sqrt(-1)", "pow(0, -1)", "log(0)", "atanh(1)", "clamp(1, 4, -2)" })
            Reject(Fault.Domain, () => Calculate<double>(bad));
        foreach (var bad in new[] { "", "1 + ", ".", "1.1.2", "[]", "1 2", "1\0", "[x", "1;2", "(1", "1)" })
            Reject(Fault.Syntax, () => Calculate<double>(bad));
        Reject(Fault.UnknownFunction, () => Calculate<double>("Add(1, 2)"));
        Reject(Fault.UnknownField, () => Calculate<double>("Math.Sqrt(9)"));
        foreach (var bad in new[] { "round()", "round(1)", "round(1, 2, 3)", "sqrt(1,2)" })
            Reject(Fault.Arity, () => Calculate<double>(bad));
    }

    private static void Limits()
    {
        Check(Calculate<double>("1".PadRight(512)) == 1);
        Reject(Fault.Limit, () => Calculate<double>(new string('1', 513)));
        Check(Calculate<double>(new string('-', 16) + "1") == 1);
        Reject(Fault.Limit, () => Calculate<double>(new string('-', 17) + "1"));
        Reject(Fault.Limit, () => Calculate<double>(new string('(', 17) + "1" + new string(')', 17)));
        Check(Calculate<double>("-" + string.Join('+', Enumerable.Repeat("1", 64))) == 62);
        Reject(Fault.Limit, () => Calculate<double>(string.Join('+', Enumerable.Repeat("1", 65))));
    }
}
