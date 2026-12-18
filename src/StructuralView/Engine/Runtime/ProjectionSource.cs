namespace Immutive.StructuralView.Engine;

/// <summary>元の左右の対応関係と差分を参照する読み取り専用情報です。</summary>
// A side-only descendant of a structural change retains the original event
// without inventing an Added/Removed event or an identity correspondence.
[System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
internal sealed class ProjectionSource
{
    private string DebuggerText => $"Before = {InspectionDebugView.OptionalPath(BeforePath)}, After = {InspectionDebugView.OptionalPath(AfterPath)}";
    private readonly AlignmentNode? alignment;

    /// <summary>変更前の対応元ノード。存在しない側はnull。</summary>
    public StructureNode? Before { get; }
    /// <summary>変更後の対応元ノード。存在しない側はnull。</summary>
    public StructureNode? After { get; }
    /// <summary>変更前の実際の元パス。存在しない側はnull。</summary>
    public StructurePath? BeforePath { get; }
    /// <summary>変更後の実際の元パス。存在しない側はnull。</summary>
    public StructurePath? AfterPath { get; }
    /// <summary>変更前の元位置。位置情報がなければnull。</summary>
    public int? BeforeIndex { get; }
    /// <summary>変更後の元位置。位置情報がなければnull。</summary>
    public int? AfterIndex { get; }
    /// <summary>この対応元に直接生じた差分。</summary>
    public Change? DirectChange => alignment?.DirectChange;
    /// <summary>この元を含む差分。祖先の追加・削除等を含みます。</summary>
    public Change? RelatedChange { get; }
    /// <summary>左右を再帰的に照合しない構造境界かどうか。</summary>
    public bool IsBoundary => alignment?.IsBoundary ?? false;
    // Internal filter for changes-only projection.
    internal bool HasChanges => alignment?.HasChanges ?? RelatedChange is not null;

    // An unchanged survivor contributes its position, but no descendant differences.
    internal bool OrderOnly { get; }

    private ProjectionSource(AlignmentNode alignment, bool orderOnly = false)
    {
        OrderOnly = orderOnly;
        this.alignment = alignment;
        Before = alignment.Before;
        After = alignment.After;
        BeforePath = alignment.BeforePath;
        AfterPath = alignment.AfterPath;
        BeforeIndex = alignment.BeforeIndex;
        AfterIndex = alignment.AfterIndex;
        RelatedChange = alignment.DirectChange;
    }

    private ProjectionSource(StructureNode node, StructurePath path, int? index,
        bool beforeSide, Change? relatedChange)
    {
        if (beforeSide)
        {
            Before = node;
            BeforePath = path;
            BeforeIndex = index;
        }
        else
        {
            After = node;
            AfterPath = path;
            AfterIndex = index;
        }
        RelatedChange = relatedChange;
    }

    internal static ProjectionSource From(ProjectionOrigin origin)
        => new(origin.Node, origin.Path, origin.Index, false, null);

    internal static ProjectionSource From(Comparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        return new(comparison.Root);
    }

    internal static ProjectionSource From(StructureNode snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!snapshot.Segment.IsRoot) throw new ArgumentException("Projection requires a root snapshot.", nameof(snapshot));
        return new(snapshot, ((PathSegment.Root)snapshot.Segment).Path, null, false, null);
    }

    // Changes-only retains ancestors of actual events. Structural changes
    // expose complete original subtrees in either mode, independently per side.
    // Enumeration reads snapshots only; no new comparisons or domain getters.
    internal IEnumerable<ProjectionSource> EnumerateChildren(bool changesOnly, bool summarizeOrder = false)
    {
        if (alignment is not null)
        {
            if (!alignment.IsBoundary && alignment.DirectChange is not (Change.Added or Change.Removed))
            {
                var children = alignment.Children;
                // A reorder needs even unchanged survivors to show both orders.
                bool reordered = alignment.DirectChange is Change.Reordered;
                for (int i = 0; i < children.Count; i++)
                {
                    if (!changesOnly || alignment.ChildHasChanges(i))
                        yield return new(children[i]);
                    else if (reordered && !summarizeOrder)
                        yield return new(children[i], orderOnly: true);
                }
                yield break;
            }
        }

        if (changesOnly && RelatedChange is null) yield break;
        foreach (var child in ExpandSide(Before, BeforePath, true, RelatedChange))
            yield return child;
        foreach (var child in ExpandSide(After, AfterPath, false, RelatedChange))
            yield return child;
    }

    private static IEnumerable<ProjectionSource> ExpandSide(StructureNode? node,
        StructurePath? path, bool beforeSide, Change? change)
    {
        if (node is not StructureNode.Group group)
            yield break;
        bool ordered = group.Kind is GroupKind.Sequence or GroupKind.KeyedSequence;
        for (int i = 0; i < group.Children.Length; i++)
        {
            var child = group.Children[i];
            yield return new(child, path!.Append(child.Segment), ordered ? group.OriginalPosition(i) : null,
                beforeSide, change);
        }
    }
}
