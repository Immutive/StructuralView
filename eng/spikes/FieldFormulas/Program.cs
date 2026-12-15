using System.Numerics;
using System.Runtime.CompilerServices;

static class Program
{
    public static void Main(string[] args)
    {
        if (args is ["--restore", var input])
        {
            var restored = FormulaStore.Restore(File.ReadAllText(input), ParcelReport.Scope(ParcelReport.Manual()),
                ParcelReport.Distance, Evaluation.Shared);
            Check(restored.Read(new(6, 8)).Values.Single().Value is 10d);
            return;
        }
        Arithmetic();
        Console.WriteLine("29 関数、decimal、入力制限、演算エラーを確認。");
        ParcelReport.Verify();
        Prices.Verify();
        Timings.Verify(args.Contains("--measure"));
        if (args is ["--save", var output])
        {
            var example = ParcelReport.Scope(Parcel.StructureSchema).Bind(ParcelReport.Diagonal, ParcelReport.Distance);
            File.WriteAllText(output, FormulaStore.Save(example));
        }
    }

    private static void Arithmetic()
    {
        (string Formula, double Expected)[] cases =
        [
            ("1 + 3 * 4 - 6 / 2", 10), ("12 / 3 / 2", 2), ("-(1 - +3)*2", 4),
            ("abs(-2)", 2), ("sign(-2)", -1), ("min(5, 9)", 5), ("max(9, 3)", 9),
            ("clamp(7, -1, 4)", 4), ("ROUND(2.5, 0)", 2), ("floor(-1.2)", -2),
            ("ceiling(1.2)", 2), ("truncate(-1.8)", -1), ("pow(3, 2)", 9), ("sqrt(25)", 5),
            ("cbrt(8)", 2), ("exp(1)", Math.E), ("log(2)", Math.Log(2)), ("log2(8)", 3),
            ("log10(100)", 2), ("sin(1)", Math.Sin(1)), ("cos(1)", Math.Cos(1)),
            ("tan(1)", Math.Tan(1)), ("asin(1)", Math.PI/2), ("acos(0)", Math.PI/2),
            ("atan(1)", Math.PI/4), ("atan2(1, 0)", Math.PI/2), ("sinh(1)", Math.Sinh(1)),
            ("cosh(1)", Math.Cosh(1)), ("tanh(1)", Math.Tanh(1)), ("asinh(1)", Math.Asinh(1)),
            ("acosh(2)", Math.Acosh(2)), ("atanh(.5)", Math.Atanh(.5))
        ];
        foreach (var (formula, expected) in cases)
            Check(Math.Abs(Calculate<double>(formula) - expected) < 1e-12);
        // 符号、項の順序、優先順位を小さな入力の全組合せで直接計算と照合。
        for (int a = -3; a <= 3; a++)
        for (int b = -3; b <= 3; b++)
        for (int c = -3; c <= 3; c++)
        {
            string text = FormattableString.Invariant($"({a}+{b})*{c}-{a}*{b}+{c}");
            Check(Calculate<double>(text) == (a + b) * c - a * b + c);
            Check(Calculate<decimal>(text) == (a + b) * c - a * b + c);
        }
        Check(Calculate<decimal>("round(0.1 + 0.2 + 1.005, 2)") == 1.30m);
        Check(Calculate<decimal>("clamp(-4, -3, 2) * abs(-4)") == -12m);
        Reject(Fault.Unsupported, () => Calculate<decimal>("sqrt(4)"));
        Reject(Fault.Overflow, () => Calculate<decimal>("79228162514264337593543950335+1"));
        Reject(Fault.DivideByZero, () => Calculate<decimal>("1/0"));
        Reject(Fault.DivideByZero, () => Calculate<double>("2 / (-0)"));
        Reject(Fault.NonFinite, () => new Expression<double>("x", _ => 0).Evaluate([double.NaN]));
        Reject(Fault.Overflow, () => Calculate<double>("exp(1000)"));
        foreach (var bad in new[] { "sqrt(-1)", "pow(0, -1)", "log(0)", "atanh(1)", "round(1, .1)", "clamp(1, 4, -2)" })
            Reject(Fault.Domain, () => Calculate<double>(bad));
        foreach (var bad in new[] { "", "1 + ", "1.1.2", "[]", "1 2", "1\0", "[x", "1;2", "(1", "1)" })
            Reject(Fault.Syntax, () => Calculate<double>(bad));
        Reject(Fault.UnknownFunction, () => Calculate<double>("Add(1, 2)"));
        Reject(Fault.Arity, () => Calculate<double>("round(1)"));
        Reject(Fault.Arity, () => Calculate<double>("sqrt(1,2)"));
        Reject(Fault.Limit, () => Calculate<double>(new string('1', 513)));
        Reject(Fault.Limit, () => Calculate<double>(new string('-', 17) + "1"));
        Reject(Fault.Limit, () => Calculate<double>(string.Join('+', Enumerable.Repeat("1", 65))));
        Check(Calculate<double>(new string('-', 16) + "1") == 1);
        Check(Calculate<double>("-" + string.Join('+', Enumerable.Repeat("1", 64))) == 62);
    }

    private static T Calculate<T>(string expression) where T : unmanaged, IFloatingPoint<T>
        => new Expression<T>(expression, r => throw new FormulaException(Fault.UnknownField, r.Offset)).Evaluate([]);

    internal static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? assertion = null)
    {
        if (!condition) throw new Exception(assertion);
    }

    internal static FormulaException Reject(Fault expected, Action run)
    {
        try { run(); }
        catch (FormulaException e) when (e.Fault == expected) { return e; }
        throw new Exception($"Expected {expected}");
    }
}
