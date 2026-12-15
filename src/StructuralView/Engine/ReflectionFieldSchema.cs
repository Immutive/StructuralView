using System.Globalization;
using System.Reflection;
using Immutive.StructuralView.Engine.Generated;

namespace Immutive.StructuralView.Engine;

internal sealed partial class ReflectionPlanBuilder
{
    internal static class ObjectDefinition<T>
    {
        internal static readonly Lazy<FieldSchema<T>> Schema = new(() =>
        {
            var schema = ReflectionDescriptor.Get(typeof(T));
            if (schema.Shape != SchemaShape.Object || schema.Members.IsEmpty)
                throw new NotSupportedException($"Expected an object with inspectable members on {typeof(T)}.");

            return GeneratedSchema<T>.ReflectedObject([.. schema.Members.OrderBy(m => m.Id, StringComparer.Ordinal)
                .Select(m => new ReflectedMember<T>(m))]).AsFieldSchema();
        });
    }

    // Adapt only the outer members needed by Extend and Group. Nested types,
    // recursive edges, collections and scalar policies use the original plan.
    private sealed class ReflectedMember<T>(SchemaMember member) : GeneratedMember<T>
    {
        private readonly bool ignored = member.Member.IsDefined(typeof(global::Immutive.StructuralView.StructureSchemaIgnoreAttribute), false);
        private readonly Lazy<object> getter = new(() =>
            ReflectionPlanBuilder.Create(nameof(TypedGetter), [typeof(T), member.ValueType], member.Member));

        internal override GeneratedAddress Address =>
            new(typeof(T), member.Member.DeclaringType, member.Name, member.Member.MemberType);
        internal override object Getter => getter.Value;
        internal override string DefinitionName => member.Id;
        internal override bool IgnoredByDefault => ignored;
        internal override Func<object?, CultureInfo, string?>? KeyFormatter =>
            ReflectionPresentation.EnumFormatter(member.ValueType);

        internal override GeneratedMember<T> WithKey<TElement, TKey>(PathSegment.Member name,
            FieldSchema<TElement> element, Func<TElement, TKey> key, IEqualityComparer<TKey> comparer,
            string? policyId, Func<object?, CultureInfo, string?>? formatter)
            => (GeneratedMember<T>)ReflectionPlanBuilder.Create(nameof(KeyedMember),
                [typeof(T), member.ValueType, typeof(TElement), typeof(TKey)],
                name, Getter, element, key, comparer, policyId, formatter);

        internal override GeneratedMember<T> WithElement<TElement>(PathSegment.Member name, FieldSchema<TElement> element)
            => AttributeKey(typeof(TElement)) is { } key
                ? (GeneratedMember<T>)ReflectionPlanBuilder.Create(nameof(AttributeKeyedMember),
                    [typeof(T), member.ValueType, typeof(TElement), key.ValueType], name, Getter, element, key.Member)
                : (GeneratedMember<T>)ReflectionPlanBuilder.Create(nameof(PositionalMember),
                    [typeof(T), member.ValueType, typeof(TElement)], name, Getter, element);

        internal override BoundGeneratedMember<T>? Bind(GeneratedPlanContext context)
        {
            if (context.Rule(member.ValueType, Address, OptionAxis.Inclusion,
                ignored ? MemberInclusion.Ignore : null) is MemberInclusion.Ignore) return null;
            if (string.IsNullOrWhiteSpace(member.Id))
                throw new InvalidOperationException($"Invalid member ID on {typeof(T)}.");

            var plan = context.Reflection.Build(member.ValueType, typeof(T), member.Member);
            return (BoundGeneratedMember<T>)ReflectionPlanBuilder.Create(nameof(BindField),
                [typeof(T), member.ValueType], member, plan, Getter);
        }
    }

    private static GeneratedMember<T> PositionalMember<T, TCollection, TElement>(PathSegment.Member name,
        Func<T, TCollection> read, FieldSchema<TElement> element) where TCollection : IReadOnlyCollection<TElement>
    {
        var sequence = GeneratedSchemaFactory.Sequence<TCollection, TElement>(static items => items, () => element.Definition);
        return GeneratedMember<T>.Create(name, read, () => sequence);
    }

    private static GeneratedMember<T> AttributeKeyedMember<T, TCollection, TElement, TKey>(PathSegment.Member name,
        Func<T, TCollection> read, FieldSchema<TElement> element, MemberInfo member)
        where TCollection : IReadOnlyCollection<TElement> where TKey : notnull
    {
        // キーを値から外しても、元の宣言と同じ取得関数と表示規則で行を照合する。
        var source = ObjectDefinition<TElement>.Schema.Value.Definition.KeyAccessors();
        return KeyedMember(name, read, element, source.Get<TKey>(member),
            EqualityComparer<TKey>.Default, null, source.GetKeyFormatter(member));
    }

    private static GeneratedMember<T> KeyedMember<T, TCollection, TElement, TKey>(
        PathSegment.Member name, Func<T, TCollection> read, FieldSchema<TElement> element,
        Func<TElement, TKey> key, IEqualityComparer<TKey> comparer, string? policyId,
        Func<object?, CultureInfo, string?>? formatter)
        where TCollection : IReadOnlyCollection<TElement> where TKey : notnull
    {
        var sequence = GeneratedSchemaFactory.KeyedCore<TCollection, TElement, TKey>(
            static items => items, () => element.Definition, key, comparer, policyId, formatter);
        return GeneratedMember<T>.Create(name, read, () => sequence);
    }

    private static object TypedGetter<T, TValue>(MemberInfo member)
        => ReflectionAccessors.CreateTyped<T, TValue>(member);

    private static BoundGeneratedMember<T> BindField<T, TValue>(
        SchemaMember member, DeferredReflectionPlan plan, Func<T, TValue> getter)
    {
        var name = DescribeMember(member, typeof(T));
        var scalar = (plan.Target as ReflectionScalarPlan<TValue>)?.Scalar;
        return new(name, (value, state, segment) => plan.InspectNode(getter(value), state, segment),
            () => scalar, rows => new TypedColumn<T, TValue>(getter, scalar!, name, rows),
            getter, plan.DescribeCatalog, null);
    }
}
