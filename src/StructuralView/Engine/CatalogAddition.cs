using System.Globalization;
using Immutive.StructuralView.Engine.Generated;

namespace Immutive.StructuralView.Engine;

// Only the catalog being built binds these members. Domain plans and previously
// bound schemas never acquire additions. A member has one definition, but its
// public reference also identifies the host catalog and the path to its parent.
internal abstract class CatalogAddition(CatalogId owner, MemberId name, Func<CultureInfo, string?>? label)
{
    internal CatalogId Owner => owner;
    internal string Name => name.Value;
    internal string Segment { get; } = "m:" + FieldPathEncoding.Encode(name.Value);
    // Keep the local member ID in logical and data paths. The qualified reference
    // below records both the addition ID and the particular destination.
    internal PathSegment.Member Member { get; } = new(name.Value, label: label);
    internal abstract Type ValueType { get; }
    internal abstract BoundReflectionMember? Reflection(Type type);

    internal static string SourcePrefix(CatalogId source) => "auto:s:" + FieldPathEncoding.Encode(source.Value) + "/";

    internal FieldReference Reference(FieldReference physical)
    {
        var path = physical.FieldId.Value;
        int start = Math.Max(5, path.LastIndexOf('/') + 1);
        return new(Owner, new(SourcePrefix(physical.CatalogId) + path[5..start] + Segment));
    }

    internal FieldReference Physical(CatalogId host, FieldReference requested, int offset)
    {
        var path = requested.FieldId.Value;
        var prefix = SourcePrefix(host);
        return path.StartsWith(prefix, StringComparison.Ordinal)
            ? new(host, new("auto:" + path[prefix.Length..offset] + "m:" + FieldPathEncoding.Encode(Member.Id)))
            : requested;
    }

    internal sealed class Batch<T>(CatalogId owner, FieldSchema<T>? scope) : FieldSchema<T>.ScalarBuilder
    {
        private readonly SortedDictionary<string, CatalogAddition> members = new(StringComparer.Ordinal);
        private bool closed;

        public override void Scalar<TValue>(MemberId memberId, Func<T, TValue> getter, Func<CultureInfo, string?>? label = null)
            => Add(memberId, getter, label);

        internal PathSegment.Member Add<TValue>(MemberId memberId, Func<T, TValue> getter, Func<CultureInfo, string?>? label)
        {
            if (closed) throw new InvalidOperationException("The builder is closed.");
            ArgumentNullException.ThrowIfNull(memberId);
            ArgumentNullException.ThrowIfNull(getter);
            if (memberId.Value.StartsWith("auto:s:", StringComparison.Ordinal))
                throw new ArgumentException("Reserved occurrence ID prefix.", nameof(memberId));
            var added = new CatalogAddition.Scalar<T, TValue>(owner, memberId, getter, scope?.Definition, label);
            members.Add(memberId.Value, added);
            return added.Member;
        }

        internal CatalogAddition[] Build(Action<Batch<T>> define)
        {
            try { define(this); }
            finally { closed = true; }
            if (members.Count == 0) throw new ArgumentException("At least one scalar is required.", nameof(define));
            return [.. members.Values];
        }
    }

    internal abstract class For<T>(CatalogId owner, MemberId name, Func<CultureInfo, string?>? label,
        GeneratedSchema<T>? scope) : CatalogAddition(owner, name, label)
    {
        internal bool Applies(GeneratedSchema<T> definition) => scope is null || ReferenceEquals(scope, definition);
        internal abstract BoundGeneratedMember<T> Generated();
        internal override BoundReflectionMember? Reflection(Type type) =>
            type == typeof(T) && (scope is null || scope.IsReflectedDefinition) ? BindReflection() : null;
        protected abstract BoundReflectionMember BindReflection();
    }

    private sealed class Scalar<T, TValue>(CatalogId owner, MemberId name, Func<T, TValue> getter,
        GeneratedSchema<T>? scope, Func<CultureInfo, string?>? label) : For<T>(owner, name, label, scope)
    {
        internal override Type ValueType => typeof(TValue);
        // Runtime declarations use the same formatting rules on both providers.
        private readonly ScalarBinding<TValue> binding = new(null, null, null);

        internal override BoundGeneratedMember<T> Generated()
        {
            return new(Member, (value, _, segment) => binding.CreateNode(getter(value), segment),
                () => binding, elements => new TypedMember<T, TValue>(getter, binding, Member, elements),
                getter, static () => new(typeof(TValue), CatalogKind.Scalar), null);
        }

        protected override BoundReflectionMember BindReflection()
        {
            var plan = new ReflectionScalarPlan<TValue>(binding);
            var elementMember = new ElementMember<T>(Member, binding,
                elements => new TypedMember<T, TValue>(getter, plan.Scalar, Member, elements));
            return new(Member, value => getter((T)value), plan, null, elementMember);
        }
    }
}
