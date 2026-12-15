using System.Runtime.CompilerServices;
using E = Immutive.StructuralView.Engine;

[assembly: InternalsVisibleTo("StructuralView.CalculationContracts")]
[assembly: InternalsVisibleTo("StructuralView.Formulas")]

namespace Immutive.StructuralView;

// The caller supplies the conversion policy, including how to handle missing values.
// The bound input keeps the converter and member ID, never the previous schema.
internal sealed class StructureCalculationInput<T, TNumber> where TNumber : unmanaged
{
    private readonly Func<DefinitionContext, E.FieldDefinition> validate;
    private readonly E.CalculationInput<T, TNumber> input;

    private StructureCalculationInput(Func<DefinitionContext, E.FieldDefinition> validate,
        E.CalculationInput<T, TNumber> input)
        => (this.validate, this.input) = (validate, input);

    internal static StructureCalculationInput<T, TNumber> From<TSource>(StructureField<T, TSource> source,
        Func<TSource, TNumber> convert)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(convert);
        if (source.Path.Steps is not [string member])
            throw new ArgumentException("Use a scalar directly on this schema.", nameof(source));
        return new(source.Validate, new(member, value => convert((TSource)value!), column =>
        {
            var typed = (E.TypedColumn<T, TSource>)column;
            typed.ShareValues();
            return index => convert(typed.ReadSlot(index));
        }));
    }

    internal E.CalculationInput<T, TNumber> Bind(DefinitionContext target)
    {
        validate(target);
        return input;
    }
}

public sealed partial class StructureSchema<T>
{
    // Only previously defined siblings may be referenced, so a calculation cannot form a cycle.
    internal StructureSchema<T> WithCalculation<TNumber>(string id, StructureFieldContract contract,
        Func<ReadOnlySpan<TNumber>, TNumber> evaluate, params StructureCalculationInput<T, TNumber>[] inputs)
        where TNumber : unmanaged
    {
        ArgumentNullException.ThrowIfNull(contract);
        if (contract.CalculationId is null) throw new ArgumentException("Expected a calculation ID.", nameof(contract));
        ArgumentNullException.ThrowIfNull(evaluate);
        ArgumentNullException.ThrowIfNull(inputs);
        var source = TransformableSchema();
        if (inputs.Length > 32) throw new ArgumentOutOfRangeException(nameof(inputs));

        var dependencies = Array.ConvertAll(inputs, input =>
        {
            ArgumentNullException.ThrowIfNull(input);
            return input.Bind(context);
        });
        var next = new DefinitionContext(context.Family, source: context);
        var result = source.Extend(b => b.Calculate(next.NewMember(id), dependencies, evaluate));
        next.Register(id, typeof(TNumber));
        next.RegisterScalar<TNumber>(id, null, null, contract, requiresCalculationId: true);
        return FromSchema(Id, result, next);
    }
}
