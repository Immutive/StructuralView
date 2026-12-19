using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace Immutive.StructuralView.Engine;

// The original key and position are sufficient for both lookup and matching.
// Keep original spellings even when the comparer recognizes aliases.
internal sealed class KeyedIndex<TKey> where TKey : notnull
{
    // Strictly increasing Int32 keys prove uniqueness under default equality.
    // Matching identical orders needs no lookup, even when some IDs are absent.
    private Dictionary<TKey, int>? positions;
    private readonly ImmutableArray<TKey> order;

    private KeyedIndex(int count, Func<int, TKey> key, IEqualityComparer<TKey> comparer)
    {
        var keys = new TKey[count];
        int read = 0;
        if (typeof(TKey) == typeof(int) && ReferenceEquals(comparer, EqualityComparer<TKey>.Default))
        {
            for (; read < count; read++)
            {
                keys[read] = key(read);
                if (read > 0 && Offset(keys[read], keys[read - 1]) <= 0) break;
            }
            if (read == count)
            {
                order = ImmutableCollectionsMarshal.AsImmutableArray(keys);
                return;
            }
            // Include the first non-increasing key in the duplicate check before invoking
            // any more getters. No captured key is read from the input twice.
            read++;
        }

        positions = new(count, comparer);
        for (int i = 0; i < read; i++) Add(positions, keys[i], i);
        for (int i = read; i < count; i++)
        {
            keys[i] = key(i);
            Add(positions, keys[i], i);
        }
        order = ImmutableCollectionsMarshal.AsImmutableArray(keys);
    }

    // Deferred maps, sets and selections already have immutable identities.
    internal KeyedIndex(ImmutableArray<TKey> keys, IEqualityComparer<TKey> comparer)
    {
        order = keys;
        if (typeof(TKey) == typeof(int) && ReferenceEquals(comparer, EqualityComparer<TKey>.Default))
        {
            int i = 1;
            while (i < keys.Length && Offset(keys[i], keys[i - 1]) > 0) i++;
            if (i >= keys.Length) return;
        }
        positions = new(keys.Length, comparer);
        for (int i = 0; i < keys.Length; i++) Add(positions, keys[i], i);
    }

    private static void Add(Dictionary<TKey, int> positions, TKey identity, int position)
    {
        if (identity is null || !positions.TryAdd(identity, position))
            throw new ArgumentException("Element keys must be non-null and unique.");
    }

    internal static KeyedIndex<TKey> Create(int count, Func<int, TKey> key, IEqualityComparer<TKey> comparer)
        => new(count, key, comparer);

    // Widen before subtraction so opposite Int32 limits never appear adjacent.
    private static long Offset(TKey key, TKey first) => (long)(int)(object)key - (int)(object)first;

    // Only called for built-in Int32 equality. Build once from the captured
    // keys, without user callbacks or any further reads of the input.
    private Dictionary<TKey, int> SparsePositions()
    {
        lock (this)
        {
            if (positions is not null) return positions;
            var lookup = new Dictionary<TKey, int>(order.Length);
            for (int i = 0; i < order.Length; i++) lookup.Add(order[i], i);
            Volatile.Write(ref positions, lookup);
            return lookup;
        }
    }

    internal bool TryGetValue(TKey key, out int position)
    {
        if (Volatile.Read(ref positions) is { } lookup) return lookup.TryGetValue(key, out position);
        // Strict increase makes the endpoints sufficient to test contiguity.
        if (order.Length > 1 && Offset(order[^1], order[0]) != order.Length - 1)
            return SparsePositions().TryGetValue(key, out position);
        long offset = order.IsEmpty ? -1 : Offset(key, order[0]);
        bool found = offset >= 0 && offset < order.Length;
        position = found ? (int)offset : 0;
        return found;
    }
    internal ImmutableArray<TKey> Keys => order;

    internal KeySlotAlignment AlignSlots(KeyedIndex<TKey> after)
    {
        var comparer = Volatile.Read(ref positions)?.Comparer ?? EqualityComparer<TKey>.Default;
        // Only bypass per-element dispatch for built-in, side-effect-free equality.
        if ((typeof(TKey) == typeof(int) || typeof(TKey) == typeof(long) || typeof(TKey) == typeof(Guid)) &&
            ReferenceEquals(comparer, EqualityComparer<TKey>.Default) &&
            order.AsSpan().SequenceEqual(after.order.AsSpan(), comparer))
            return new(order.Length, null, [], false);

        int[]? mapping=null;
        int matched=0,previous=-1;
        bool reordered=false;
        for(int i=0;i<after.order.Length;i++)
        {
            var key=after.order[i];
            int old=i<order.Length && comparer.Equals(order[i],key)
                ? i : TryGetValue(key, out var position) ? position : -1;
            if(old!=i && mapping is null)
            {
                mapping=new int[after.order.Length];
                for(int j=0;j<i;j++)mapping[j]=j;
            }
            if(mapping is not null)mapping[i]=old;
            if(old<0)continue;
            matched++;
            if(old<previous)reordered=true;
            previous=old;
        }
        int[] removed=matched==order.Length?[]:new int[order.Length-matched];
        if(removed.Length!=0)
        {
            int next=0;
            for(int i=0;i<order.Length;i++)
                if(!after.TryGetValue(order[i],out _))removed[next++]=i;
        }
        return new(after.order.Length,mapping,removed,reordered);
    }
}

// A compact position-only alignment. For the common same-order case,
// the identity mapping is implicit: no pair array or key rehashing.
internal sealed class KeySlotAlignment(int afterCount,int[]? beforeForAfter,int[] removed,bool reordered)
{
    internal int Count=>checked(removed.Length+afterCount);
    internal bool Reordered=>reordered;
    internal bool IsIdentity=>beforeForAfter is null && removed.Length==0;
    internal (int Before,int After) this[int slot]
    {
        get
        {
            if((uint)slot>=(uint)Count)throw new ArgumentOutOfRangeException(nameof(slot));
            if(slot<removed.Length)return(removed[slot],-1);
            int current=slot-removed.Length;
            return(beforeForAfter is null?current:beforeForAfter[current],current);
        }
    }
}
