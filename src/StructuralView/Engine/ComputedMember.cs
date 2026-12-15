using System.Globalization;
using System.Runtime.CompilerServices;
using System.Reflection;
using Immutive.StructuralView.Engine.Generated;

namespace Immutive.StructuralView.Engine;

internal readonly record struct CalculationInput<T, TValue>(string MemberId,
    Func<object?, TValue> Convert, Func<IVisitColumn<T>, Func<int, TValue>> BindColumn);

// A bound expression only knows sibling offsets. Its inputs belong to the current
// object or to the same physical row in the existing value columns.
internal sealed record BoundCalculation<T>(
    Func<StructureNode.Group, StructureNode> Read,
    Action<IVisitColumn<T>[], int> BindColumns);

internal sealed class ComputedMember<T, TValue>(MemberId id, CalculationInput<T, TValue>[] inputs,
    Func<ReadOnlySpan<TValue>, TValue> evaluate) : GeneratedMember<T> where TValue : unmanaged
{
    private readonly PathSegment.Member name = new(id.Value, presentationOwner: typeof(T));
    internal override string DefinitionName => name.Id;
    internal override Type DeclaredType => typeof(TValue);
    internal override GeneratedMember<T> WithElement<TElement>(PathSegment.Member name, FieldSchema<TElement> element)
        => throw new NotSupportedException("A scalar calculation has no element schema.");
    internal override GeneratedAddress Address => new(typeof(T), null, name.Id, MemberTypes.Property);
    internal override bool IgnoredByDefault => false;
    internal override Func<object?, CultureInfo, string?>? KeyFormatter => null;
    internal override object Getter => throw new NotSupportedException("A calculated key needs an independent getter.");

    internal override BoundGeneratedMember<T> Bind(GeneratedPlanContext context)
    {
        var scalar = GeneratedSchema<TValue>.Scalar(null, null, null).Bind(context, Address).Scalar!;
        // A calculation cannot run on a raw source outside its evaluation.
        Func<T, TValue> unavailable = static _ => throw new InvalidOperationException("Missing calculation inputs.");
        return new(name, static (_, _, _) => throw new InvalidOperationException("Missing calculation inputs."),
            () => scalar, rows => new TypedColumn<T, TValue>(unavailable, scalar, name, rows),
            unavailable, static () => new(typeof(TValue), CatalogKind.Scalar), null,
            layout => BindSlots(layout, scalar));
    }

    private BoundCalculation<T> BindSlots(MemberLayout layout, ScalarBinding<TValue> scalar)
    {
        int[] slots = Array.ConvertAll(inputs, input =>
        {
            int slot = layout.Find(input.MemberId);
            return slot >= 0 ? slot : throw new ArgumentException(
                $"Cannot remove '{input.MemberId}' while '{name.Id}' depends on it.");
        });

        StructureNode Read(StructureNode.Group group)
        {
            Span<TValue> values = Unsafe.SizeOf<TValue>() <= 16
                ? stackalloc TValue[slots.Length] : new TValue[slots.Length];
            for (int i = 0; i < slots.Length; i++)
                values[i] = inputs[i].Convert(((StructureNode.Scalar)group.Children[slots[i]]).Value);
            return scalar.CreateNode(evaluate(values), name);
        }

        void BindColumns(IVisitColumn<T>[] columns, int output)
        {
            var sources = new Func<int, TValue>[slots.Length];
            for (int i = 0; i < slots.Length; i++) sources[i] = inputs[i].BindColumn(columns[slots[i]]);
            ((TypedColumn<T, TValue>)columns[output]).ShareValues(row =>
            {
                Span<TValue> values = Unsafe.SizeOf<TValue>() <= 16
                    ? stackalloc TValue[sources.Length] : new TValue[sources.Length];
                for (int i = 0; i < sources.Length; i++) values[i] = sources[i](row);
                return evaluate(values);
            });
        }
        return new(Read, BindColumns);
    }
}
