using System.Globalization;

namespace Immutive.StructuralView.Engine;

// Typed keys are stored and validated once; the public path segment is
// materialized only when a caller requests that key or a change needs it.
internal interface IKeySlots
{
    int Count { get; }
    IInspectionEquality Policy { get; }
    PathSegment.Key KeyAt(int index);
    bool TryFind(object? key,out int index);
    int FindIn(int slot, IKeySlots peer);
    KeySlotAlignment? TryAlign(IKeySlots after);
}

internal sealed class TypedKeySlots<K>:IKeySlots where K:notnull
{
    private readonly KeyedIndex<K> index;
    private readonly DeferredInspectionList<PathSegment.Key> segments;

    internal TypedKeySlots(int count,Func<int,K> key,IEqualityComparer<K> comparer,IInspectionEquality policy,
        Func<object?,CultureInfo,string?>? formatter,Func<object?,CultureInfo,string?>? standard)
        : this(KeyedIndex<K>.Create(count,key,comparer),new ScalarMetadata(policy, formatter, standard)) { }

    internal TypedKeySlots(KeyedIndex<K> keys, ScalarMetadata metadata)
    {
        Policy=metadata.Policy;
        index=keys;
        segments=new(index.Keys.Length,i=>new(index.Keys[i],metadata));
    }

    internal IReadOnlyList<K> Values=>index.Keys;
    public int Count=>segments.Count;
    public IInspectionEquality Policy { get; }
    public PathSegment.Key KeyAt(int slot)=>segments[slot];
    public bool TryFind(object? key,out int slot)
    {
        if(key is K typed && index.TryGetValue(typed,out slot))return true;
        slot=-1;
        return false;
    }
    public int FindIn(int slot, IKeySlots peer)
        => peer is TypedKeySlots<K> other && InspectionIdentity.SamePolicy(Policy,other.Policy) &&
            other.index.TryGetValue(index.Keys[slot], out int position) ? position : -1;

    public KeySlotAlignment? TryAlign(IKeySlots after)
        =>after is TypedKeySlots<K> typed && InspectionIdentity.SamePolicy(Policy,typed.Policy)
            ?index.AlignSlots(typed.index):null;
}
