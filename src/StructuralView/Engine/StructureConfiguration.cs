using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Immutive.StructuralView.Engine;

/// <summary>Immutable per-operation configuration. Comparers and delegates supplied by
/// callers must themselves be stable and thread-safe.</summary>
internal sealed class StructureConfiguration
{
    internal StructureConfiguration(Dictionary<RuleAddress, OptionRule> rules)
        => Rules = rules.ToFrozenDictionary();

    internal FrozenDictionary<RuleAddress, OptionRule> Rules { get; }

    // Reopening a group as its own schema must keep the shape chosen at the
    // placement, even if the declared type normally denotes an atomic value.
    private StructureConfiguration(FrozenDictionary<RuleAddress, OptionRule> rules, Decomposition root, object? equality)
        => (Rules, Root, RootEquality) = (rules, root, equality);

    internal Decomposition? Root { get; }
    internal object? RootEquality { get; }
    internal StructureConfiguration ForChild(FieldKind kind, object? equality)
        => new(Rules, kind == FieldKind.Scalar ? Decomposition.Atomic : Decomposition.Structural, equality);

    // Cache ownership follows the immutable options snapshot. Weak keys avoid
    // rooting otherwise collectible schema types or generated descriptor sets.
    private readonly ConditionalWeakTable<object,Lazy<object>> plans = new();
    // The plan depends on the schema and immutable settings, never on an input.
    // Only a cache miss needs a closure. Lazy publishes both results and failures.
    internal TPlan GetPlan<TKey, TPlan>(TKey key, Func<TKey, StructureConfiguration, TPlan> bind)
        where TKey : class where TPlan : class
        => (TPlan)plans.GetOrAdd(key, static (schema, state) =>
            new Lazy<object>(() => state.Bind((TKey)schema, state.Options)),
            (Bind: bind, Options: this)).Value;

    internal void ValidateMembers(Type owner,IEnumerable<MemberInfo> members)
    {
        var available=members.ToArray();
        foreach(var pair in Rules)
            if(pair.Key.DeclaredType==owner&&pair.Key.Member is MemberInfo member&&!available.Any(candidate=>RuleAddress.SameMember(candidate,member)))
                throw new NotSupportedException($"No effective declared member for {owner}.{member.Name}.");
    }

    // The containing declared type scopes a selected member; type-level
    // decomposition/equality/formatting are scoped to its declared value type.
    internal object? Resolve(Type containingType, MemberInfo? member, Type valueType,
        OptionAxis axis, object? memberAttribute = null, object? typeAttribute = null,
        object? defaultValue = null)
    {
        if (member is not null && Rules.TryGetValue(new(containingType,member,axis),out var local))
            return local.Value;
        if (memberAttribute is not null) return memberAttribute;
        if (Rules.TryGetValue(new(valueType,null,axis),out var global))
            return global.Value;
        return typeAttribute ?? defaultValue;
    }

    /// <summary>既定設定を表す不変インスタンス。</summary>
    public static StructureConfiguration Empty { get; } = new([]);
    /// <summary>独立した設定Builderを生成します。</summary>
    public static StructureRules CreateBuilder() => new();
}

internal enum OptionAxis { Inclusion, Decomposition, Equality, Identity, ElementDecomposition, ElementEquality }
internal enum MemberInclusion { Include, Ignore }
internal enum Decomposition { Atomic, Structural }

internal readonly record struct RuleAddress(Type DeclaredType, MemberInfo? Member, OptionAxis Axis)
{
    // Reflection may expose the same inherited member through a different
    // ReflectedType. The declared slot, not that lookup context, is its identity.
    internal static bool SameMember(MemberInfo? a,MemberInfo? b)
        => ReferenceEquals(a,b)||a is not null&&b is not null&&
            a.DeclaringType==b.DeclaringType&&a.MemberType==b.MemberType&&
            StringComparer.Ordinal.Equals(a.Name,b.Name);

    public bool Equals(RuleAddress other)
        => DeclaredType==other.DeclaredType&&Axis==other.Axis&&SameMember(Member,other.Member);
    public override int GetHashCode()
        => HashCode.Combine(DeclaredType,Axis,Member?.DeclaringType,Member?.MemberType,Member?.Name);
}
internal sealed record OptionRule(object Value);

// The backend provides accessors; rule registration supplies the closed typed
// composition. This does not require runtime tuple construction or Compile().
internal interface IKeyAccessorSource<T>
{
    Func<T,TValue> Get<TValue>(MemberInfo member);
    Func<object?,CultureInfo,string?>? GetKeyFormatter(MemberInfo member);
}

internal interface IKeyPlanFactory<T,TPlan>
{
    TPlan Positional();
    TPlan Keyed<TKey>(Func<T,TKey> key, IEqualityComparer<TKey> comparer,
        string? policyId,Func<object?,CultureInfo,string?>? standardFormatter,MemberInfo? directMember=null) where TKey:notnull;
}

internal interface IKeyRule<T>
{
    Type KeyType { get; }
    TPlan Bind<TPlan>(IKeyAccessorSource<T> accessors, IKeyPlanFactory<T,TPlan> factory);
}

internal sealed record PositionalRule<T> : IKeyRule<T>
{
    public Type KeyType => typeof(void);
    public TPlan Bind<TPlan>(IKeyAccessorSource<T> accessors,IKeyPlanFactory<T,TPlan> factory)
        => factory.Positional();
}

internal sealed record KeyRule<T,TKey>(MemberInfo First, MemberInfo? Second,
    IEqualityComparer<TKey> Comparer,string? PolicyId,
    Func<IKeyAccessorSource<T>,Func<T,TKey>> BindKey) : IKeyRule<T> where TKey:notnull
{
    public Type KeyType => typeof(TKey);
    public TPlan Bind<TPlan>(IKeyAccessorSource<T> accessors,IKeyPlanFactory<T,TPlan> factory)
        => factory.Keyed(BindKey(accessors),Comparer,PolicyId,
            Second is null?accessors.GetKeyFormatter(First):null,Second is null?First:null);
}

internal sealed record ComputedKeyRule<T,TKey>(Func<T,TKey> Selector,
    IEqualityComparer<TKey> Comparer, string? PolicyId) : IKeyRule<T> where TKey:notnull
{
    public Type KeyType => typeof(TKey);

    public TPlan Bind<TPlan>(IKeyAccessorSource<T> accessors, IKeyPlanFactory<T,TPlan> factory)
        => factory.Keyed(value =>
        {
            if (value is null) throw new ArgumentException("A keyed sequence element cannot be null.");
            var key = Selector(value);
            if (key is null) throw new ArgumentException("Element keys cannot be null.");
            return key;
        }, Comparer, PolicyId, null);
}

internal static class KeyRules
{
    internal static KeyRule<T,K> Single<T,K>(MemberInfo member,IEqualityComparer<K>? comparer,string? policyId)
        where K:notnull
        => new(member,null,comparer??EqualityComparer<K>.Default,policyId,source=>
        {
            var read=source.Get<K>(member);
            return value=>
            {
                if(value is null)throw new ArgumentException("A keyed sequence element cannot be null.");
                var key=read(value);
                if(key is null)throw new ArgumentException("Element keys cannot be null.");
                return key;
            };
        });


}
