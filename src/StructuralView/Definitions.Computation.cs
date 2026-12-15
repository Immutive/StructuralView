using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("TypedComputation")]
[assembly: InternalsVisibleTo("FieldFormulas")]

namespace Immutive.StructuralView;

// #43 の検証用。参照は先に定義した同じ階層の単一値に限定する。
// 計算を追加してから次の式を組み立てるため循環を作れない。
public sealed partial class StructureSchema<T>
{
    internal StructureSchema<T> WithCalculation<TValue>(string id, StructureFieldContract contract,
        Func<ReadOnlySpan<TValue>, TValue> evaluate, params StructureField<T, TValue>[] inputs)
        where TValue : unmanaged
    {
        ArgumentNullException.ThrowIfNull(contract);
        if (contract.CalculationId is null) throw new ArgumentException("Expected a calculation ID.", nameof(contract));
        ArgumentNullException.ThrowIfNull(evaluate);
        ArgumentNullException.ThrowIfNull(inputs);
        var source = ReusableSchema();
        if (typeof(TValue) != typeof(double) && typeof(TValue) != typeof(decimal))
            throw new NotSupportedException("The trial supports double and decimal.");
        if (inputs.Length > 32) throw new ArgumentOutOfRangeException(nameof(inputs));

        var names = Array.ConvertAll(inputs, field =>
        {
            ArgumentNullException.ThrowIfNull(field);
            field.Validate(context);
            if (field.Path.Steps is not [string member])
                throw new ArgumentException("Use a scalar from this object.", nameof(inputs));
            return member;
        });
        var next = new DefinitionContext(context.Family, source: context);
        var result = source.Extend(b => b.Calculate(next.NewMember(id), names, evaluate));
        next.Register(id, typeof(TValue));
        next.RegisterScalar<TValue>(id, null, null, contract);
        return FromSchema(Id, result, next);
    }
}
