using System.Collections.Immutable;
using System.Globalization;
using Node = Immutive.StructuralView.Engine.StructureNode;
using Segment = Immutive.StructuralView.Engine.PathSegment;

namespace Immutive.StructuralView.Engine;

internal static partial class InspectionRuntime
{
    private static Node ApplyScalarPolicy(Node node, IInspectionEquality? policy)
        => policy is null ? node : node is Node.Scalar scalar
            ? new Node.Scalar(scalar.Segment, scalar.Value, policy, scalar.Formatter, scalar.StandardFormatter)
            : throw new InvalidOperationException("Scalar policy requires a scalar node.");

    internal static Node.Group InspectSequence<T>(BclCollectionPolicies policies, IReadOnlyCollection<T> values, Segment segment, Type declaredType,
        Func<T,Segment,Node> inspect, ScalarBinding<T>? scalar, bool deferChildren)
    {
        var kind = policies.SequenceKind(values);
        var comparer = EffectiveValueComparer(policies.SequencePolicy(values), scalar?.UsesNativeScalarEquality == true);
        var policy = InspectionIdentity.Create(comparer);
        var explicitPolicy = scalar?.ExplicitScalarPolicy;
        if(deferChildren && kind==GroupKind.Sequence)
        {
            // Non-indexable sources are enumerated once, not retained as
            // a suspended iterator. The payload getters still remain lazy.
            var indexed=values as IReadOnlyList<T> ?? values.ToArray();
            if(scalar is not null)
            {
                var typed=new TypedScalarSequence<T>(indexed,scalar,comparer,policy);
                return Node.Group.DeferredScalars(segment,typed,declaredType,policy??explicitPolicy);
            }
            return Node.Group.DeferredSequence(segment,indexed.Count,
                i=>ApplyScalarPolicy(inspect(indexed[i],new Segment.Index(i)),policy),
                declaredType,policy??explicitPolicy,elementSlots:new ElementSlots<T>(i=>indexed[i]));
        }
        var children = ImmutableArray.CreateBuilder<Node>(values.Count);
        foreach (var value in values)
            children.Add(ApplyScalarPolicy(inspect(value, new Segment.Index(children.Count)), policy));
        return new(segment, kind,
            children.Count == children.Capacity ? children.MoveToImmutable() : children.ToImmutable(),
            valuePolicy: policy ?? explicitPolicy, declaredType: declaredType);
    }

    private static Node.Group InspectKeyed<T,K>(IEnumerable<T> values, Segment segment, Type declaredType,
        GroupKind kind, Func<T,K> key, Func<K,Segment.Key> identity, Func<T,Segment,Node> inspect,
        IInspectionEquality keyPolicy, IInspectionEquality? valuePolicy,
        bool deferChildren=false,Func<IReadOnlyList<T>,object>? createSlots=null, int capacityHint=0) where K:notnull
    {
        if(deferChildren)
        {
            // 辞書と集合は照合のために全キーを集める。件数が分かれば途中の再確保を避ける。
            // 派生型で再実装できる ICollection<T>.Count の呼び出しは避ける。
            var payloads = new List<T>(capacityHint);
            var keys = capacityHint > 0 ? ImmutableArray.CreateBuilder<Segment.Key>(capacityHint)
                : ImmutableArray.CreateBuilder<Segment.Key>();
            foreach(var value in values)
            {
                keys.Add(identity(key(value)));
                payloads.Add(value);
            }
            var identities=keys.DrainToImmutable();
            return Node.Group.DeferredKeyed(segment,kind,identities,keyPolicy,
                i=>inspect(payloads[i],identities[i]),declaredType,valuePolicy,
                elementSlots:createSlots?.Invoke(payloads)??new ElementSlots<T>(i=>payloads[i]));
        }
        int capacity = values.TryGetNonEnumeratedCount(out int count) ? count : 0;
        var children = ImmutableArray.CreateBuilder<Node>(capacity);
        foreach (var value in values)
            children.Add(inspect(value, identity(key(value))));
        // Group validates unique identities and matching key policy.
        return new(segment, kind, children.Count == children.Capacity ? children.MoveToImmutable() : children.ToImmutable(),
            keyPolicy, valuePolicy, declaredType: declaredType);
    }

    private static Segment.Key KeySegment<K>(K key, ScalarMetadata metadata) where K:notnull
    {
        ArgumentNullException.ThrowIfNull(key);
        return new(key, metadata);
    }

    internal static Node.Group InspectConfiguredKeyedSequence<T,K>(BclCollectionPolicies policies, IEnumerable<T> values, Segment segment, Type declaredType,
        Func<T,K> key, IEqualityComparer<K> comparer, string? policyId, Func<T,Segment,Node> inspect,
        Func<object?,CultureInfo,string?>? standard, Func<object?,CultureInfo,string?>? formatter,
        IInspectionEquality? valuePolicy,bool deferChildren=false) where K:notnull
    {
        policies.RequireDefaultSequencePolicy(values);
        var policy = InspectionIdentity.CreateTyped(comparer, policyId);
        var metadata = new ScalarMetadata(policy, formatter, standard);
        // Keep user-defined hash and equality callbacks on their original path.
        // For built-in identities the index can store keys without boxing every
        // value or constructing path segments for unselected elements.
        if (deferChildren && ReferenceEquals(comparer, EqualityComparer<K>.Default) &&
            (typeof(K).IsPrimitive || typeof(K).IsEnum || typeof(K) == typeof(Guid) || typeof(K) == typeof(string)))
            return InspectKeyedElements(values, segment, declaredType, key, comparer, inspect, metadata, valuePolicy);
        return InspectKeyed(values, segment, declaredType, GroupKind.KeyedSequence, key,
            k => KeySegment(k, metadata), inspect, policy, valuePolicy,deferChildren);
    }

    private static Node.Group InspectKeyedElements<T,K>(IEnumerable<T> values, Segment segment, Type declaredType,
        Func<T,K> key, IEqualityComparer<K> comparer, Func<T,Segment,Node> inspect,
        ScalarMetadata metadata, IInspectionEquality? valuePolicy) where K:notnull
    {
        var (payloads, keys) = CaptureKeyedElements(values, key, comparer);
        var slots = new TypedKeySlots<K>(keys, metadata);
        return Node.Group.DeferredKeyed(segment, slots,
            i => inspect(payloads[i], slots.KeyAt(i)), declaredType, valuePolicy,
            typedElements: null, elementSlots: new ElementSlots<T>(i => payloads[i]));
    }

    internal static (List<T> Rows, KeyedIndex<K> Index) CaptureKeyedElements<T,K>(
        IEnumerable<T> values, Func<T,K> key, IEqualityComparer<K> comparer) where K:notnull
    {
        // Enumerate once, without calling a custom Count or indexer. As in
        // InspectKeyed, finish all key reads before reporting duplicates.
        int capacity = values switch { T[] array => array.Length, List<T> list => list.Count,
            ImmutableArray<T> items => items.Length, _ => 0 };
        var payloads = new List<T>(capacity);
        var keys = ImmutableArray.CreateBuilder<K>(capacity);
        foreach (var value in values)
        {
            var identity = key(value);
            ArgumentNullException.ThrowIfNull(identity, nameof(key));
            keys.Add(identity);
            payloads.Add(value);
        }
        return (payloads, new(keys.DrainToImmutable(), comparer));
    }

    internal static Node.Group InspectMap<K,V>(BclCollectionPolicies policies, IReadOnlyDictionary<K,V> map, Segment segment, Type declaredType,
        Func<V,Segment,Node> inspect, bool nativeScalar, IInspectionEquality? explicitPolicy,
        Func<object?,CultureInfo,string?>? standard, Func<object?,CultureInfo,string?>? formatter,
        bool deferChildren=false) where K:notnull
    {
        var (key, value, ordered) = policies.MapPolicy(map);
        var kp = InspectionIdentity.CreateTyped(key);
        var vp = InspectionIdentity.Create(EffectiveValueComparer(value, nativeScalar));
        var metadata = new ScalarMetadata(kp, formatter, standard);
        return InspectKeyed(map, segment, declaredType, ordered ? GroupKind.KeyedSequence : GroupKind.Map,
            x => x.Key, k => KeySegment(k, metadata),
            (x,s) => ApplyScalarPolicy(inspect(x.Value,s),vp), kp, explicitPolicy ?? vp,deferChildren,
            payloads=>new ElementSlots<V>(i=>payloads[i].Value),
            capacityHint: map is Dictionary<K,V> dictionary ? dictionary.Count : 0);
    }

    internal static Node.Group InspectSet<T>(BclCollectionPolicies policies, IReadOnlySet<T> values, Segment segment, Type declaredType,
        Func<T,Segment,Node> inspect, IInspectionEquality? explicitPolicy,
        Func<object?,CultureInfo,string?>? standard, Func<object?,CultureInfo,string?>? formatter,
        bool deferChildren=false)
    {
        var comparer = policies.SetPolicy(values);
        var policy = InspectionIdentity.CreateTyped(comparer);
        var metadata = new ScalarMetadata(policy, formatter, standard);
        return InspectKeyed(values,segment,declaredType,GroupKind.Set,x=>new SetKey<T>(x),
            k=>new Segment.Key(k.Value,metadata),inspect,policy,explicitPolicy,deferChildren,
            capacityHint: values is HashSet<T> set ? set.Count : 0);
    }

    internal static Node.Group InspectFlags<T>(ulong bits, Func<ulong,T> fromBits,
        Func<object?,CultureInfo,string?>? formatter, Segment segment) where T:struct,Enum
    {
        var children = ImmutableArray.CreateBuilder<Node>();
        var policy = InspectionEquality<T>.Default;
        var metadata = new ScalarMetadata(policy, null, formatter);
        while (bits != 0)
        {
            var value = fromBits(TakeLowestBit(ref bits));
            children.Add(new Node.Scalar(new Segment.Key(value,metadata),value,metadata));
        }
        return new(segment,GroupKind.Set,children.ToImmutable(),policy,declaredType:typeof(T));
    }

}
