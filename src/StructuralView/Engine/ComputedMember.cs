using System.Globalization;
using System.Reflection;
using Immutive.StructuralView.Engine.Generated;

namespace Immutive.StructuralView.Engine;

// A bound expression only knows sibling offsets. Its inputs belong to the current
// object or to the same physical row in the existing value columns.
internal sealed record BoundCalculation<T>(
    Func<StructureNode.Group, StructureNode> Read,
    Action<IVisitColumn<T>[], int> BindColumns);

internal sealed class ComputedMember<T, TValue>(MemberId id, string[] inputs,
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
        int[] slots = Array.ConvertAll(inputs, layout.Find);
        if (slots.Contains(-1)) throw new ArgumentException("Missing input in this definition.");

        StructureNode Read(StructureNode.Group group)
        {
            Span<TValue> values = stackalloc TValue[slots.Length];
            for (int i = 0; i < slots.Length; i++)
                values[i] = (TValue)((StructureNode.Scalar)group.Children[slots[i]]).Value!;
            return scalar.CreateNode(evaluate(values), name);
        }

        void BindColumns(IVisitColumn<T>[] columns, int output)
        {
            var sources = Array.ConvertAll(slots, i => (TypedColumn<T, TValue>)columns[i]);
            foreach (var source in sources) source.ShareValues();
            ((TypedColumn<T, TValue>)columns[output]).ShareValues(row =>
            {
                Span<TValue> values = stackalloc TValue[sources.Length];
                for (int i = 0; i < sources.Length; i++) values[i] = sources[i].ReadSlot(row);
                return evaluate(values);
            });
        }
        return new(Read, BindColumns);
    }
}
