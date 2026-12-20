using System.Globalization;
using System.Reflection;
using Immutive.StructuralView.Engine.Generated;

namespace Immutive.StructuralView.Engine;

internal sealed partial class ReflectionPlanBuilder
{
    internal static class ObjectDefinition<T>
    {
        internal static readonly Lazy<FieldSchema<T>> Schema = new(() => Create(null));

        internal static FieldSchema<T> Create(StructureConfiguration? rules)
        {
            var schema = ReflectionDescriptor.Get(typeof(T));
            if (schema.Shape != SchemaShape.Object || schema.Members.IsEmpty)
                throw new NotSupportedException($"Expected an object with inspectable members on {typeof(T)}.");

            return GeneratedSchema<T>.ReflectedObject([.. schema.Members.OrderBy(m => m.Id, StringComparer.Ordinal)
                .Select(m => new ReflectedMember<T>(m, rules))]).AsFieldSchema();
        }
    }

    // Adapt only the outer members needed by Extend and Group. Nested types,
    // recursive edges, collections and scalar policies use the original plan.
    private sealed class ReflectedMember<T>(SchemaMember member, StructureConfiguration? rules, GeneratedMember<T>? positional = null) : GeneratedMember<T>
    {
        private readonly bool ignored = rules?.Rules.GetValueOrDefault(new(typeof(T), member.Member, OptionAxis.Inclusion))?.Value
            is MemberInclusion inclusion ? inclusion == MemberInclusion.Ignore
            : member.Member.IsDefined(typeof(StructureSchemaIgnoreAttribute), false);
        private readonly Lazy<object>? getter = positional is not null ? null : new(() =>
            ReflectionPlanBuilder.Create(nameof(TypedGetter), [typeof(T), member.ValueType], member.Member));

        internal override GeneratedAddress Address =>
            new(typeof(T), member.Member.DeclaringType, member.Name, member.Member.MemberType);
        internal override object Getter => positional?.Getter ?? getter!.Value;
        internal override Type DeclaredType => member.ValueType;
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
        {
            // 辞書の値の型を通常の一覧でも使う場合、一覧用のキーは辞書の照合に使わない。
            if (Nullable.GetUnderlyingType(member.ValueType) == typeof(TElement))
                return (GeneratedMember<T>)ReflectionPlanBuilder.Create(nameof(NullableMember),
                    [typeof(T), typeof(TElement)], name, Getter, element);
            var collection = ReflectionDescriptor.Get(member.ValueType);
            if (collection.Shape == SchemaShape.Map)
                return (GeneratedMember<T>)ReflectionPlanBuilder.Create(nameof(MapMember),
                    [typeof(T), member.ValueType, collection.Arguments[0], typeof(TElement)], name, Getter, element);

            if (rules?.Resolve(typeof(T), member.Member, typeof(TElement), OptionAxis.Identity) is IKeyRule<TElement> rule)
                return rule.Bind(new ReflectionKeyAccessors<TElement>(), new TransformedKeys<TElement>(this, name, element));

            if (AttributeKey(typeof(TElement)) is { } key)
                return (GeneratedMember<T>)ReflectionPlanBuilder.Create(nameof(AttributeKeyedMember),
                    [typeof(T), member.ValueType, typeof(TElement), key.ValueType], name, Getter, element, key.Member);

            return Positional(name, element);
        }

        private GeneratedMember<T> Positional<TElement>(PathSegment.Member name, FieldSchema<TElement> element)
        {
            // 位置で照合する繰り返しには後から WithKey を適用できる。
            // 宣言されたコレクション型とその型を使う WithKey を残し、実行計画だけを差し替える。
            var revised = positional?.WithElement(name, element)
                ?? (GeneratedMember<T>)ReflectionPlanBuilder.Create(nameof(PositionalMember),
                    [typeof(T), member.ValueType, typeof(TElement)], name, Getter, element);
            return new ReflectedMember<T>(member, rules, revised);
        }

        private sealed class TransformedKeys<TElement>(ReflectedMember<T> source, PathSegment.Member name,
            FieldSchema<TElement> element) : IKeyPlanFactory<TElement, GeneratedMember<T>>
        {
            public GeneratedMember<T> Positional() => source.Positional(name, element);

            public GeneratedMember<T> Keyed<TKey>(Func<TElement, TKey> key, IEqualityComparer<TKey> comparer,
                string? policyId, Func<object?, CultureInfo, string?>? standardFormatter, MemberInfo? directMember = null)
                where TKey : notnull
                => source.WithKey(name, element, key, comparer, policyId, standardFormatter);
        }

        internal override BoundGeneratedMember<T>? Bind(GeneratedPlanContext context)
        {
            if (positional is not null) return positional.Bind(context);
            if (context.Rule(member.ValueType, Address, OptionAxis.Inclusion,
                ignored ? MemberInclusion.Ignore : null) is MemberInclusion.Ignore) return null;
            if (string.IsNullOrWhiteSpace(member.Id))
                throw new InvalidOperationException($"Invalid member ID on {typeof(T)}.");

            var plan = context.ReflectionFor(rules).Build(member.ValueType, typeof(T), member.Member);
            return (BoundGeneratedMember<T>)ReflectionPlanBuilder.Create(nameof(BindField),
                [typeof(T), member.ValueType], member, plan, Getter);
        }
    }

    private static GeneratedMember<T> NullableMember<T, TValue>(PathSegment.Member name,
        Func<T, TValue?> read, FieldSchema<TValue> child) where TValue : struct
        => GeneratedMember<T>.Create(name, read, () => GeneratedSchemaFactory.Nullable(() => child.Definition));

    private static GeneratedMember<T> MapMember<T, TCollection, TKey, TValue>(PathSegment.Member name,
        Func<T, TCollection> read, FieldSchema<TValue> element)
        where TCollection : IReadOnlyDictionary<TKey, TValue> where TKey : notnull
    {
        var map = GeneratedSchemaFactory.Map<TCollection, TKey, TValue>(static items => items,
            () => element.Definition, ReflectionPresentation.EnumFormatter(typeof(TKey)), null);
        return GeneratedMember<T>.Create(name, read, () => map);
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
        // キーを値から外しても、元の宣言と同じ取得関数と表示規則で要素を照合する。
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
        var name = DescribeMember(member, typeof(T), plan);
        var scalar = (plan.Target as ReflectionScalarPlan<TValue>)?.Scalar;
        return new(name, (value, state, segment) => plan.InspectNode(getter(value), state, segment),
            () => scalar, elements => new TypedMember<T, TValue>(getter, scalar!, name, elements),
            getter, plan.DescribeCatalog, null, Read: source => getter((T)source));
    }
}
