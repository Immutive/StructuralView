using System.Collections.Immutable;
using System.Runtime.ExceptionServices;

namespace Immutive.StructuralView.Engine;

/// <summary>元の左右の検査結果とメモ化された差分を保持する比較結果です。</summary>
/// <remarks>入力は不変かつ非循環で、未評価の値・比較ポリシーは結果の利用中も安定している必要があります。</remarks>
[System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
internal sealed class Comparison
{
    private IEnumerable<Change>? completedChanges;
    private readonly Lazy<StructureNode> before;
    private readonly Lazy<StructureNode> after;
    private static readonly IEnumerable<Change> Empty = ImmutableArray<Change>.Empty;
    private AlignmentNode? root;
    private readonly bool shared;
    private string DebuggerText => Volatile.Read(ref completedChanges) is { } completed
        ? $"Changes = {completed.Count()}" : "Changes = <deferred>";

    internal Comparison(Func<StructureNode> inspectBefore, Func<StructureNode> inspectAfter, bool shared)
    {
        this.shared = shared;
        before = new(inspectBefore);
        after = shared ? before : new(inspectAfter);
    }

    // The two Lazy instances already memoize all user code and failures.
    // Publish only a bare alignment here, before any expansion can begin.
    private AlignmentNode CreateRoot()
    {
        var left = Before;
        var right = After;
        var candidate = left.Segment is PathSegment.Root a && right.Segment is PathSegment.Root b &&
            (ReferenceEquals(a, b) || a.Owner is not null && ReferenceEquals(a.Owner, b.Owner))
            ? new AlignmentNode(left, right, a.Path, b.Path, null, null)
            : new AlignmentNode(left, right, StructurePath.Root, StructurePath.Root, null, null);
        return Interlocked.CompareExchange(ref root, candidate, null) ?? candidate;
    }

    /// <summary>変更前の検査結果。必要時にルートを評価します。</summary>
    public StructureNode Before => before.Value;
    /// <summary>変更後の検査結果。必要時にルートを評価します。</summary>
    public StructureNode After => after.Value;
    internal AlignmentNode Root => Volatile.Read(ref root) ?? CreateRoot();

    /// <summary>最初の差分まで評価し、変更の有無を取得します。</summary>
    public bool HasChanges
    {
        get
        {
            if (shared) return false;
            if (Volatile.Read(ref completedChanges) is { } completed) return completed.Any();
            if (Root.HasChanges) return true;
            // Only a negative probe has completed the entire traversal.
            // Publish the same empty sequence as a completed enumeration.
            Interlocked.CompareExchange(ref completedChanges, Empty, null);
            return false;
        }
    }

    /// <summary>元の比較順序で差分を遅延列挙します。評価した差分を再利用します。</summary>
    public IEnumerable<Change> Changes => shared ? Empty
        : Volatile.Read(ref completedChanges) ?? EnumerateAndCache();

    // StructureComparison caches projected changes itself. Avoid holding two lists;
    // the alignment still memoizes each comparison, including partial enumeration.
    internal IEnumerable<Change> StreamChanges() => shared ? Empty
        : Volatile.Read(ref completedChanges) ?? Root.EnumerateChanges();

    internal bool Visit(IChangeVisitor visitor) => shared || Root.Visit(visitor);

    private IEnumerable<Change> EnumerateAndCache()
    {
        if (Volatile.Read(ref completedChanges) is { } completed)
        {
            foreach (var change in completed) yield return change;
            yield break;
        }
        Change? first = null;
        ImmutableArray<Change>.Builder? collected = null;
        foreach (var change in Root.EnumerateChanges())
        {
            yield return change;
            // Partial enumeration does not retain a suspended source or a
            // buffer on the comparison itself.
            if (first is null) first = change;
            else
            {
                if (collected is null)
                {
                    collected = ImmutableArray.CreateBuilder<Change>();
                    collected.Add(first);
                }
                collected.Add(change);
            }
        }
        IEnumerable<Change> result = collected is not null ? collected.DrainToImmutable()
            : first is not null ? ImmutableArray.Create(first) : Empty;
        Interlocked.CompareExchange(ref completedChanges, result, null);
    }
}

internal sealed class AlignmentNode(StructureNode? before, StructureNode? after,
    StructurePath? beforePath, StructurePath? afterPath, int? beforeIndex, int? afterIndex)
{
    internal StructureNode? Before { get; } = before;
    internal StructureNode? After { get; } = after;
    internal StructurePath? BeforePath { get; } = beforePath;
    internal StructurePath? AfterPath { get; } = afterPath;
    internal int? BeforeIndex { get; } = beforeIndex;
    internal int? AfterIndex { get; } = afterIndex;

    internal sealed record Expansion(bool IsBoundary, Change? DirectChange, IReadOnlyList<AlignmentNode> Children,
        IElementComparison? Elements = null);

    // Installed only while constructing an unpublished alignment slot.
    internal IMemberComparison? MemberComparison { get; private set; }
    internal int ElementIndex { get; private set; }
    internal void BindElement(IElementComparison? comparison, int index)
    {
        if (comparison is IScalarRangeComparison range && index < range.MatchedCount)
            BindScalarChange(range.GetChange(index));
        else if (comparison is IMemberComparison members && members.SupportsElement(index))
        {
            MemberComparison = members;
            ElementIndex = index;
        }
    }
    internal void BindScalarChange(Change? change)
        => expansion=new(false,change,[]);
    private Expansion? expansion;
    private ExceptionDispatchInfo? failure;
    private bool? hasChanges;

    internal bool IsBoundary => GetExpansion().IsBoundary;
    internal Change? DirectChange => GetExpansion().DirectChange;
    internal IReadOnlyList<AlignmentNode> Children => GetExpansion().Children;

    // Probe the same memoized slots as EnumerateChanges before allocating
    // an element, its paths and its member alignments for a filtered projection.
    internal bool ChildHasChanges(int index)
    {
        if (ReferenceEquals(Before, After)) return false;
        if (MemberComparison is { } members)
            return members.GetChange(ElementIndex, index) is not null;

        var state = GetExpansion();
        if (state.Elements is IScalarRangeComparison range && index < range.MatchedCount)
            return range.GetChange(index) is not null;
        if (state.Elements is not IMemberComparison typed || !typed.SupportsElement(index))
            return state.Children[index].HasChanges;
        for (int member = 0; member < typed.MemberCount; member++)
            if (typed.GetChange(index, member) is not null) return true;
        return false;
    }

    internal bool HasChanges
    {
        get
        {
            lock (this)
                return hasChanges ??= EnumerateChanges().Any();
        }
    }

    private Expansion GetExpansion()
    {
        var current = Volatile.Read(ref expansion);
        if (current is not null) return current;
        Volatile.Read(ref failure)?.Throw();
        lock (this)
        {
            current = expansion;
            if (current is not null) return current;
            failure?.Throw();
            try
            {
                current = StructureNodeExtensions.Expand(this);
                Volatile.Write(ref expansion, current);
                return current;
            }
            catch (Exception ex)
            {
                Volatile.Write(ref failure, ExceptionDispatchInfo.Capture(ex));
                throw;
            }
        }
    }

    // Same expansion, order, key alignment and boundary changes as EnumerateChanges.
    // The comparison here is private to a single visit. Never bypass published slots.
    internal bool Visit(IChangeVisitor visitor)
    {
        if (Before is not null && ReferenceEquals(Before, After)) return true;
        var state = GetExpansion();
        var elements = state.Elements;
        int start = elements?.VisitPrefix(visitor) ?? 0;
        if (start < 0) return false;
        int count = state.Children.Count;
        for (int i = start; i < count; i++)
            if (!(elements?.TryVisit(i, visitor) ?? state.Children[i].Visit(visitor))) return false;
        return state.DirectChange is null || StructureVisits.Notify(state.DirectChange, visitor);
    }

    internal IEnumerable<Change> EnumerateChanges()
    {
        // A shared inspection has no changes; projection may still expand
        // its children when a full view is explicitly requested.
        if (Before is not null && ReferenceEquals(Before, After)) yield break;
        var state = GetExpansion();
        int start=0;
        if(state.Elements is IScalarRangeComparison range)
        {
            foreach(var change in range.EnumerateMatchedChanges())yield return change;
            start=range.MatchedCount;
        }
        var members = state.Elements as IMemberComparison;
        for (int i=start; i<state.Children.Count; i++)
        {
            if (members is not null && members.SupportsElement(i))
            {
                for (int member = 0; member < members.MemberCount; member++)
                    if (members.GetChange(i, member) is { } change) yield return change;
            }
            else
            {
                var child = state.Children[i];
                if (child.Before is not null && ReferenceEquals(child.Before, child.After)) continue;
                var nested = child.GetExpansion();
                if (nested.Children.Count == 0)
                {
                    if (nested.DirectChange is { } direct) yield return direct;
                }
                else
                    foreach (var change in child.EnumerateChanges())
                        yield return change;
            }
        }
        if (state.DirectChange is not null) yield return state.DirectChange;
    }
}
