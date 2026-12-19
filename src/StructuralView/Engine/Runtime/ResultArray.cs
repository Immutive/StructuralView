using System.Collections;
using System.Collections.Immutable;

namespace Immutive.StructuralView.Engine;

/// <summary>要素の順序と内容で比較する、読み取り専用の検査結果配列です。</summary>
/// <typeparam name="T">要素の型。</typeparam>
/// <remarks>既定値は空配列と等価です。要素は EqualityComparer&lt;T&gt;.Default で比較します。</remarks>
[System.Diagnostics.DebuggerDisplay("Count = {Count}")]
internal readonly struct ResultArray<T> : IEquatable<ResultArray<T>>, IReadOnlyList<T>
{
    private readonly ImmutableArray<T> storage;
    private readonly DeferredItems<T>? deferred;
    internal ResultArray(ImmutableArray<T> items) => storage = items;
    internal ResultArray(DeferredItems<T> items) => deferred = items;
    private ImmutableArray<T> Items => storage.IsDefault ? ImmutableArray<T>.Empty : storage;

    internal DeferredItems<T>? Deferred => deferred;
    internal int Length => Count;

    /// <summary>要素数を取得します。</summary>
    public int Count => deferred?.Count ?? (storage.IsDefault ? 0 : storage.Length);
    /// <summary>0から始まる位置にある要素を取得します。</summary>
    /// <param name="index">要素の位置。</param>
    public T this[int index] => deferred is null ? Items[index] : deferred[index];
    /// <summary>格納順に要素を列挙します。</summary>
    public Enumerator GetEnumerator() => new(this);

    /// <summary>検査結果配列の読み取り専用列挙子。内部の格納形式を公開しません。</summary>
    public struct Enumerator
    {
        private readonly ResultArray<T> items;
        private int next;
        internal Enumerator(ResultArray<T> items) { this.items=items; next=0; }
        /// <summary>現在の要素を取得します。</summary>
        public T Current => items[next-1];
        /// <summary>次の要素へ進みます。既定値の列挙子は空です。</summary>
        public bool MoveNext()
        {
            if(next>=items.Count) return false;
            next++;
            return true;
        }
    }
    IEnumerator<T> IEnumerable<T>.GetEnumerator() => deferred is null ? ((IEnumerable<T>)Items).GetEnumerator() : deferred.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<T>)this).GetEnumerator();

    /// <inheritdoc/>
    public bool Equals(ResultArray<T> other)
    {
        if (deferred is null && other.deferred is null && Items == other.Items ||
            deferred is not null && ReferenceEquals(deferred, other.deferred)) return true;
        if (Count != other.Count) return false;
        var comparer = EqualityComparer<T>.Default;
        for (int i = 0; i < Count; i++)
            if (!comparer.Equals(this[i], other[i])) return false;
        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ResultArray<T> other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Count);
        foreach (var item in this) hash.Add(item);
        return hash.ToHashCode();
    }

    /// <summary>要素の順序と内容が一致するかを判定します。</summary>
    public static bool operator ==(ResultArray<T> left, ResultArray<T> right) => left.Equals(right);
    /// <summary>要素の順序または内容が異なるかを判定します。</summary>
    public static bool operator !=(ResultArray<T> left, ResultArray<T> right) => !left.Equals(right);
}

// Traversal reads Count for every element, including on a cached tree.
// Both member and page storage expose the same fixed size without interface dispatch.
internal abstract class DeferredItems<T>(int length) : IReadOnlyList<T>
{
    protected readonly int count = length;
    public int Count => count;
    public abstract T this[int index] { get; }

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < count; i++) yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

// Page allocation is on demand. Cache hits are lock-free;
// first evaluation is serialized per page, not per individual Lazy object.
internal sealed class DeferredInspectionList<T> : DeferredItems<T>
{
    // One bit per slot. Successes and failures are both published by Ready.
    private const int PageSize = sizeof(ulong) * 8;
    private sealed class Page(int length)
    {
        // Ready distinguishes a cached null from an unvisited slot. In particular
        // a whole page of equal comparisons needs no change-reference array.
        internal T[]? Values;
        // Mark unused bits in the final page as complete.
        internal ulong Ready = ~(ulong.MaxValue >> (PageSize - length));
        internal ulong Evaluating;
        internal System.Runtime.ExceptionServices.ExceptionDispatchInfo?[]? Errors;

        internal T Read(int offset)
        {
            Errors?[offset]?.Throw();
            return Values is { } values ? values[offset] : default!;
        }
    }

    // A single child is common in a restricted tree. Avoid the page table,
    // page and values array for that case. The factory is cleared only after
    // publishing either the value (including null) or the captured exception.
    private sealed class Single
    {
        internal T Value = default!;
        internal System.Runtime.ExceptionServices.ExceptionDispatchInfo? Error;
    }

    // Small lists keep direct indexing. Larger lists allocate a block of page
    // references only when a reader visits one of its slots.
    private const int PagesPerBlock = 256;
    private const int DirectPages = 4096; // 32 KiB of references on 64-bit runtimes.
    private readonly object storage; // Single, Page?[] or Page?[][]
    private Func<int,T>? factory;
    private int remainingPages;

    internal DeferredInspectionList(int count, Func<int,T> factory) : base(count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentNullException.ThrowIfNull(factory);
        remainingPages = count / PageSize + (count % PageSize == 0 ? 0 : 1);
        storage = count == 1 ? new Single()
            : remainingPages <= DirectPages ? new Page?[remainingPages]
            : new Page?[(remainingPages + PagesPerBlock - 1) / PagesPerBlock][];
        this.factory = count == 0 ? null : factory;
    }

    internal bool HoldsFactory => Volatile.Read(ref factory) is not null;

    public override T this[int index]
    {
        get
        {
            if ((uint)index >= (uint)count) throw new IndexOutOfRangeException();
            if (count == 1) return ReadSingle((Single)storage);
            int pageIndex = (int)((uint)index / PageSize);
            int offset = index & (PageSize - 1);
            Page?[] pages;
            int slot = pageIndex;
            if (count <= DirectPages * PageSize)
                pages = (Page?[])storage;
            else
            {
                var blocks = (Page?[][])storage;
                int block = (int)((uint)pageIndex / PagesPerBlock);
                pages = Volatile.Read(ref blocks[block]) ?? AllocateBlock(blocks, block);
                slot = pageIndex & (PagesPerBlock - 1);
            }
            var page = Volatile.Read(ref pages[slot]);
            if (page is null)
            {
                var candidate = new Page(Math.Min(PageSize,count-pageIndex*PageSize));
                page = Interlocked.CompareExchange(ref pages[slot],candidate,null) ?? candidate;
            }
            ulong bit = 1UL << offset;
            if ((Volatile.Read(ref page.Ready) & bit) != 0)
                return page.Read(offset);
            lock (page)
            {
                if ((page.Ready & bit) != 0) return page.Read(offset);
                if ((page.Evaluating & bit) != 0)
                    throw new InvalidOperationException("Reentrant deferred slot evaluation.");
                page.Evaluating |= bit;
                try
                {
                    T value = factory!(index);
                    if (value is not null)
                    {
                        var values = page.Values ??= new T[Math.Min(PageSize, count-pageIndex*PageSize)];
                        values[offset] = value;
                    }
                    return value;
                }
                catch (Exception ex)
                {
                    page.Errors ??= new System.Runtime.ExceptionServices.ExceptionDispatchInfo?[Math.Min(PageSize, count-pageIndex*PageSize)];
                    page.Errors[offset] = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex);
                    throw;
                }
                finally
                {
                    page.Evaluating &= ~bit;
                    // Nested evaluation can complete other slots on this page.
                    ulong ready = page.Ready | bit;
                    Volatile.Write(ref page.Ready, ready);
                    if (ready == ulong.MaxValue && Interlocked.Decrement(ref remainingPages) == 0)
                        Volatile.Write(ref factory,null);
                }
            }
        }
    }

    private Page?[] AllocateBlock(Page?[][] blocks, int index)
    {
        int pages = 1 + (count - 1) / PageSize;
        var candidate = new Page?[Math.Min(PagesPerBlock, pages - index * PagesPerBlock)];
        return Interlocked.CompareExchange(ref blocks[index],candidate,null) ?? candidate;
    }

    private T ReadSingle(Single slot)
    {
        if (Volatile.Read(ref factory) is not null)
        {
            lock (slot)
            {
                if (factory is { } read)
                {
                    if (remainingPages == 0)
                        throw new InvalidOperationException("Reentrant deferred slot evaluation.");
                    remainingPages = 0;
                    try
                    {
                        slot.Value = read(0);
                    }
                    catch (Exception error)
                    {
                        slot.Error = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error);
                        throw;
                    }
                    finally
                    {
                        Volatile.Write(ref factory, null);
                    }
                }
            }
        }
        slot.Error?.Throw();
        return slot.Value;
    }
}
