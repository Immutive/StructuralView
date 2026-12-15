using System.Numerics;
using Immutive.StructuralView;
using Immutive.StructuralView.Formulas;
using static StructuralView.FormulaTests.Assertions;

namespace StructuralView.FormulaTests;

internal static class Conversions
{
    private sealed record Price<T>(T Cost);
    private static readonly Rule Value = new("value/v1", "result", "unit");

    internal static void Verify()
    {
        Both<sbyte>();
        Both<byte>();
        Both<short>();
        Both<ushort>();
        Both<int>();
        Both<uint>();
        Accepted<long, decimal>();
        Accepted<ulong, decimal>();
        Accepted<decimal, decimal>();
        Accepted<double, double>();
        Accepted<float, double>();
        Accepted<Half, double>();

        Rejected<long, double>();
        Rejected<ulong, double>();
        Rejected<float, decimal>();
        Rejected<Half, decimal>();
        Rejected<double, decimal>();
        Rejected<decimal, double>();
        Rejected<Int128, decimal>();
        Rejected<UInt128, double>();

        Floating<double>();
        Floating<float>();
        Floating<Half>();
        NullableCost<decimal>();
        NullableCost<double>();
    }

    private static void Both<T>() where T : unmanaged, INumberBase<T>, IMinMaxValue<T>
    {
        Accepted<T, decimal>();
        Accepted<T, double>();
    }

    private static void Accepted<T, TNumber>()
        where T : unmanaged, INumberBase<T>, IMinMaxValue<T>
        where TNumber : unmanaged, IFloatingPoint<TNumber>
    {
        int reads = 0;
        var schema = StructureSchema.Define<Price<T>>("prices", b =>
        {
            b.Scalar("Cost", x => { reads++; return x.Cost; });
            b.Scalar<int>("Unused", _ => throw new InvalidOperationException("Unexpected read."));
        });
        var scope = new FormulaScope<Price<T>, TNumber>(schema, inputs =>
        {
            inputs.Allow("cost", schema.GetField<T>("Cost"));
            inputs.Allow("unused", schema.GetField<int>("Unused"));
        });
        var result = scope.Bind("[cost]", Value);
        Check(reads == 0);
        Check(result.Evaluate(new(T.MinValue)) == TNumber.CreateChecked(T.MinValue));
        Check(result.Evaluate(new(T.MaxValue)) == TNumber.CreateChecked(T.MaxValue));
        Check(reads == 2);
    }

    private static void Rejected<T, TNumber>()
        where T : unmanaged, INumberBase<T>
        where TNumber : unmanaged, IFloatingPoint<TNumber>
    {
        // いまの値が 1 でも、型の全範囲で精度を保てなければ登録時に拒否する。
        int reads = 0;
        var schema = StructureSchema.Define<Price<T>>("prices", b =>
        {
            b.Scalar("Cost", _ => { reads++; return T.One; });
            b.Scalar<T?>("Optional", _ => { reads++; return T.One; });
        });
        Throws<ArgumentException>(() => new FormulaScope<Price<T>, TNumber>(schema,
            inputs => inputs.Allow("cost", schema.GetField<T>("Cost"))));
        Throws<ArgumentException>(() => new FormulaScope<Price<T>, TNumber>(schema,
            inputs => inputs.Allow("cost", schema.GetField<T?>("Optional"))));
        Check(reads == 0);
    }

    private static void Floating<T>() where T : unmanaged, IFloatingPointIeee754<T>
    {
        var schema = StructureSchema.Define<Price<T>>("prices", b => b.Scalar("Cost", x => x.Cost));
        var scope = new FormulaScope<Price<T>, double>(schema, inputs => inputs.Allow("cost", schema.GetField<T>("Cost")));
        var result = scope.Bind("[cost]", Value);
        Check(result.Evaluate(new(T.Epsilon)) == double.CreateChecked(T.Epsilon));
        Check(double.IsNegative(result.Evaluate(new(T.NegativeZero))));
        foreach (var value in new[] { T.NaN, T.PositiveInfinity, T.NegativeInfinity })
            Reject(Fault.NonFinite, () => result.Evaluate(new(value)));
    }

    private static void NullableCost<TNumber>() where TNumber : unmanaged, IFloatingPoint<TNumber>
    {
        int reads = 0;
        var schema = StructureSchema.Define<Price<int?>>("prices", b =>
            b.Scalar("Cost", x => { reads++; return x.Cost; }));
        var scope = new FormulaScope<Price<int?>, TNumber>(schema,
            inputs => inputs.Allow("cost", schema.GetField<int?>("Cost")));
        var result = scope.Bind("1 + [cost] + [cost]", Value);
        Check(result.Evaluate(new(0)) == TNumber.One);
        Check(Reject(Fault.Missing, () => result.Evaluate(new((int?)null))).Offset == 4);
        Check(reads == 2);
    }
}
