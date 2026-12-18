using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Immutive.StructuralView.Engine;

// Internal normalized rules. Rule binding (attributes and typed/path options)
// is separate from the tree transformation. No comparison or presentation
// callback is invoked by this engine.
internal readonly record struct ProjectionRule(bool Ignore = false, int? Order = null,
    bool Flatten = false, bool ComposeName = false, string Separator = ".",
    ProjectionShape Shape = ProjectionShape.Original, DisplayKeyRule? DisplayKey = null,
    Func<CultureInfo,string?>? SeparatorProvider = null);

/// <summary>コレクションの表示キーの取得元。</summary>
internal enum DisplayKeyKind
{
    /// <summary>元の比較用Identity。</summary>
    Identity,
    /// <summary>元の位置。</summary>
    SourceIndex,
    /// <summary>投影後の位置。</summary>
    ProjectedIndex,
    /// <summary>元の直接Scalarメンバー。</summary>
    Member
}
internal sealed record DisplayKeyRule(DisplayKeyKind Kind, string? MemberId = null);

/// <summary>元構造に対する投影形状。</summary>
internal enum ProjectionShape
{
    /// <summary>元の構造形状。</summary>
    Original,
    /// <summary>キー付きシーケンスの連番表示。</summary>
    AsList,
    /// <summary>辞書のエントリ表示。</summary>
    AsEntries
}
/// <summary>元ノードまたは投影による合成行の役割。</summary>
internal enum ProjectionRole
{
    /// <summary>元のノードを表す行。</summary>
    Node,
    /// <summary>合成辞書エントリ行。</summary>
    MapEntry,
    /// <summary>合成辞書キー行。</summary>
    MapKey
}

/// <summary>元の差分が投影結果に表れる範囲。</summary>
internal enum ProjectionVisibility
{
    /// <summary>元差分が表示されない。</summary>
    Hidden,
    /// <summary>元差分の一部が表示される。</summary>
    PartiallyVisible,
    /// <summary>元差分が表示される。</summary>
    Visible
}
internal enum ProjectionSide { Before, After }

/// <summary>投影行の片側の元ノードとアドレス。投影後の位置とは独立します。</summary>
internal sealed class ProjectionOrigin
{
    internal ProjectionOrigin(StructureNode node,StructurePath path,int? index)
    { Node=node; Path=path; Index=index; }
    /// <summary>片側の元ノード。</summary>
    public StructureNode Node { get; }
    /// <summary>片側の実際の元パス。</summary>
    public StructurePath Path { get; }
    /// <summary>位置情報。存在しなければnull。</summary>
    public int? Index { get; }
}

internal readonly record struct ProjectionNamePart(PathSegment Segment, string Separator, ProjectionOrigin Origin,
    Func<CultureInfo,string?>? SeparatorProvider = null);

/// <summary>元の比較意味論を変更しない、読み取り専用の投影結果ノード。</summary>
/// <remarks>子の評価・格納方式は契約に含めません。同じ投影内の対応はSourceで確認します。</remarks>
[System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
internal sealed class ProjectedNode
{
    private string DebuggerText => InspectionDebugView.Projected(this);
    internal ProjectedNode(ProjectionSource Source,ProjectionOrigin Origin,
        ImmutableArray<ProjectionNamePart> Name,ImmutableArray<ProjectedNode> Children,int? Index,
        ProjectionRole Role=ProjectionRole.Node,ProjectionShape Shape=ProjectionShape.Original,
        DisplayKeyRule? DisplayKey=null)
    {
        source=Source;
        this.Origin=Origin;
        name=Name;
        children=ImmutableCollectionsMarshal.AsArray(Children) ?? Array.Empty<ProjectedNode>();
        this.Index=Index;
        this.Role=Role;
        this.Shape=Shape;
        this.DisplayKey=DisplayKey;
    }
    // When the snapshot is already in display order, the origin alone describes
    // this row. Its source and projected children need only exist when observed.
    private ProjectionSource? source;
    // A private lock until the branch is opened, then the immutable child array.
    // Only the first reader builds rows, including for very wide sequences.
    private object children;
    private readonly ImmutableArray<ProjectionNamePart> name;

    internal ProjectedNode(ProjectionOrigin origin, int? index, ProjectionSource? source = null)
    {
        this.source = source;
        Origin = origin;
        Index = index;
        if (index is null) name = [];
        children = origin.Node is StructureNode.Group { Children.Count: > 0 }
            ? new object() : Array.Empty<ProjectedNode>();
    }

    /// <summary>対応する左右の元情報。同じ投影内で対応する行は共有します。</summary>
    public ProjectionSource Source
    {
        get
        {
            if (Volatile.Read(ref source) is { } existing) return existing;
            var created = ProjectionSource.From(Origin);
            return Interlocked.CompareExchange(ref source, created, null) ?? created;
        }
    }
    /// <summary>この行の片側の元情報。</summary>
    public ProjectionOrigin Origin { get; }
    internal ImmutableArray<ProjectionNamePart> ExplicitName => name;
    internal ImmutableArray<ProjectionNamePart> Name => name.IsDefault
        ? [new(Origin.Node.Segment, "", Origin)] : name;
    // An unexpanded branch always has the same shape as its source. A
    // transformed one must use the actual visible count, even when zero.
    internal int ChildCount => Volatile.Read(ref children) is ProjectedNode[] rows
        ? rows.Length : Origin.Node.GetChildren().Count;

    internal ImmutableArray<ProjectedNode> ChildArray
    {
        get
        {
            object state = Volatile.Read(ref children);
            return ImmutableCollectionsMarshal.AsImmutableArray(state as ProjectedNode[] ?? Open(state));
        }
    }

    private ProjectedNode[] Open(object gate)
    {
        lock (gate)
        {
            if (children is ProjectedNode[] cached) return cached;
            var rows = Expand();
            Volatile.Write(ref children, rows);
            return rows;
        }
    }

    private ProjectedNode[] Expand()
    {
        var group = (StructureNode.Group)Origin.Node;
        bool ordered = group.Kind is GroupKind.Sequence or GroupKind.KeyedSequence;
        var rows = new ProjectedNode[group.Children.Count];
        for (int i = 0; i < group.Children.Count; i++)
        {
            var child = group.Children[i];
            var origin = new ProjectionOrigin(child, Origin.Path.Append(child.Segment),
                ordered ? group.OriginalPosition(i) : null);
            rows[i] = new ProjectedNode(origin, i);
        }
        return rows;
    }
    /// <summary>投影された直下の子。格納形式や参照同一性を保証しません。</summary>
    public IEnumerable<ProjectedNode> Children => ChildArray;
    /// <summary>位置情報。存在しなければnull。</summary>
    public int? Index { get; }
    /// <summary>元ノードまたは合成行の役割。</summary>
    public ProjectionRole Role { get; }
    /// <summary>出力構造の投影形状。</summary>
    public ProjectionShape Shape { get; }
    internal DisplayKeyRule? DisplayKey { get; }

    internal ProjectedNode WithPosition(int position,DisplayKeyRule? key)
        =>new(Source,Origin,Name,ChildArray,position,Role,Shape,key);

    internal ProjectedNode WithName(ImmutableArray<ProjectionNamePart> name)
        =>new(Source,Origin,name,ChildArray,Index,Role,Shape,DisplayKey);

    internal ProjectedNode AsEntryValue()
        =>new(Source,Origin,[],ChildArray,1,Role,Shape,DisplayKey);

    /// <summary>この行が直接表す元の差分。合成行や祖先差分の子孫ではnullです。</summary>
    public Change? DirectChange => Role == ProjectionRole.Node ? source?.DirectChange : null;
    // Raw value convenience for internal tests and rendering.
    internal object? Value => Role switch
    {
        ProjectionRole.MapKey => ((PathSegment.Key)Origin.Node.Segment).Value,
        ProjectionRole.Node when Origin.Node is StructureNode.Scalar scalar => scalar.Value,
        _ => null
    };
}

/// <summary>左右の投影ツリーと元の差分の可視性。</summary>
[System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
internal sealed class ProjectedComparison
{
    private string DebuggerText => $"Changes = {Changes.Count}, Before = {(Before is null ? "hidden" : "present")}, After = {(After is null ? "hidden" : "present")}";
    internal ProjectedComparison(ProjectedNode? before,ProjectedNode? after,
        ImmutableArray<(Change Change,ProjectionVisibility Visibility)> changes)
    { Before=before; After=after; Changes=new(changes); }

    /// <summary>変更前の投影ルート。除外時はnull。</summary>
    public ProjectedNode? Before { get; }
    /// <summary>変更後の投影ルート。除外時はnull。</summary>
    public ProjectedNode? After { get; }
    /// <summary>元の全差分と各差分の可視性。非表示差分も保持します。</summary>
    public ResultArray<(Change Change,ProjectionVisibility Visibility)> Changes { get; }
}

internal static class ProjectionEngine
{
    // The source is built once and reused on both sides, so no additional
    // key equality calls or comparison matching is required for projection.
    private sealed record SourceTree(ProjectionSource Source, ImmutableArray<SourceTree> Children);

    private sealed class Coverage
    {
        internal bool SummarizeOrder;
        internal bool Visible;
        internal bool Hidden;
        internal Dictionary<ProjectionSource,int>? BeforeRows;
    }

    internal static ProjectedNode? Project(StructureNode snapshot,
        Func<ProjectionOrigin,ProjectionRule>? rules = null)
    {
        var source = ProjectionSource.From(snapshot);
        if (rules is null && CanReuseShape(snapshot))
            return new ProjectedNode(new ProjectionOrigin(snapshot, source.AfterPath!, null), null, source);
        return Render(Build(source,false),ProjectionSide.After,rules ?? Default,null,true).SingleOrDefault();
    }

    // Project has always evaluated the input in depth-first order, including
    // exceptions in descendants. Preserve that timing even for an unchanged
    // shape. Attribute rules use the general renderer and the same cached slots.
    private static bool CanReuseShape(StructureNode node)
    {
        if (node.Segment is PathSegment.Member { ProjectionDefaults: not null }) return false;
        if (node is StructureNode.Group group)
            foreach (var child in group.Children)
                if (!CanReuseShape(child)) return false;
        return true;
    }

    internal static ProjectedComparison Project(Comparison comparison,bool changesOnly,
        Func<ProjectionOrigin,ProjectionRule>? beforeRules = null,
        Func<ProjectionOrigin,ProjectionRule>? afterRules = null, bool summarizeOrder = false)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        // Summary consumers read the complete order from the change itself.
        // Placement rules can hide survivors or re-sort them, so never elide
        // rows when such rules have to be evaluated.
        if (summarizeOrder)
        {
            if (!changesOnly || beforeRules is not null || afterRules is not null)
                throw new ArgumentException("Order summaries require unshaped differences.");
            beforeRules = afterRules = static _ => new ProjectionRule();
        }
        var tree=Build(ProjectionSource.From(comparison),changesOnly,summarizeOrder);
        var coverage=new Dictionary<Change,Coverage>(ReferenceEqualityComparer.Instance);
        foreach(var change in comparison.Changes) coverage.Add(change,new() { SummarizeOrder = summarizeOrder });
        var before=Render(tree,ProjectionSide.Before,beforeRules??Default,coverage,true).SingleOrDefault();
        var after=Render(tree,ProjectionSide.After,afterRules??Default,coverage,true).SingleOrDefault();
        return new(before,after,comparison.Changes.Select(change=>
        {
            var state=coverage[change];
            return (change,state.Visible
                ? state.Hidden ? ProjectionVisibility.PartiallyVisible : ProjectionVisibility.Visible
                : ProjectionVisibility.Hidden);
        }).ToImmutableArray());
    }

    private static ProjectionRule Default(ProjectionOrigin origin) => ProjectionRules.Empty.Resolve(origin);

    private static SourceTree Build(ProjectionSource source,bool changesOnly,bool summarizeOrder = false)
    {
        if ((changesOnly && source.OrderOnly) ||
            (source.Before is not StructureNode.Group && source.After is not StructureNode.Group))
            return new(source, []);
        ImmutableArray<SourceTree>.Builder? children = null;
        foreach (var child in source.EnumerateChildren(changesOnly,summarizeOrder))
            (children ??= ImmutableArray.CreateBuilder<SourceTree>()).Add(Build(child, changesOnly, summarizeOrder));
        return new(source, children?.DrainToImmutable() ?? []);
    }

    private static ProjectionOrigin? Origin(ProjectionSource source,ProjectionSide side)
        => side==ProjectionSide.Before
            ? source.Before is {} b ? new(b,source.BeforePath!,source.BeforeIndex) : null
            : source.After is {} a ? new(a,source.AfterPath!,source.AfterIndex) : null;

    private static void Mark(ProjectionSource source,Dictionary<Change,Coverage>? coverage,bool visible)
    {
        if(coverage is null || source.RelatedChange is not {} change || change is Change.Reordered) return;
        var state=coverage[change];
        if(visible) state.Visible=true;
        else state.Hidden=true;
    }

    private static void Hide(SourceTree tree,ProjectionSide side,Dictionary<Change,Coverage>? coverage)
    {
        if(Origin(tree.Source,side) is null) return;
        Mark(tree.Source,coverage,false);
        foreach(var child in tree.Children) Hide(child,side,coverage);
    }

    // Consider only pairs visible on both sides. Reading projected positions
    // in after order detects inversions without calling any key comparer.
    private static void RecordOrder(Coverage coverage, ProjectionSide side,
        ImmutableArray<ProjectedNode>.Builder rows, Change.Reordered change)
    {
        if (coverage.SummarizeOrder)
        {
            coverage.Visible = true;
            return;
        }
        if (side == ProjectionSide.Before)
        {
            coverage.BeforeRows = new(rows.Count, ReferenceEqualityComparer.Instance);
            foreach (var row in rows)
                if (row.Source.After is not null) coverage.BeforeRows.Add(row.Source, coverage.BeforeRows.Count);
            return;
        }
        if (coverage.BeforeRows is not { } before) return;
        int maximum = -1, count = 0;
        foreach (var row in rows)
        {
            if (!before.TryGetValue(row.Source, out int position)) continue;
            coverage.Visible |= position < maximum;
            maximum = Math.Max(maximum, position);
            count++;
        }
        coverage.Hidden = count != change.BeforeOrder.Length;
        coverage.BeforeRows = null;
    }

    private static readonly DisplayKeyRule ListKey = new(DisplayKeyKind.ProjectedIndex);

    private static ProjectedNode Entry(ProjectedNode value, int position)
    {
        var key = new ProjectedNode(value.Source, value.Origin, value.Name, [], 0, ProjectionRole.MapKey);
        if (value.Origin.Node is StructureNode.Scalar { IsMapKey: true })
            return new(value.Source, value.Origin, [], [key], position, ProjectionRole.MapEntry);
        return new(value.Source, value.Origin, [], [key, value.AsEntryValue()],
            position, ProjectionRole.MapEntry);
    }

    // A flattened row yields zero or more siblings. The root is never
    // flattened, and only Object children of an Object parent may be flattened.
    // Empty groups remain rows so emptiness and structural events are visible.
    private static ImmutableArray<ProjectedNode> Render(SourceTree tree,ProjectionSide side,
        Func<ProjectionOrigin,ProjectionRule> rules,Dictionary<Change,Coverage>? coverage,
        bool root,GroupKind? parentKind = null, ProjectionRule? resolved = null)
    {
        var origin=Origin(tree.Source,side);
        if(origin is null) return [];
        var rule=resolved??rules(origin);
        if(rule.Ignore)
        {
            Hide(tree,side,coverage);
            return [];
        }

        var group=origin.Node as StructureNode.Group;
        bool isNull=origin.Node is StructureNode.Scalar { Value: null };
        if(rule.Flatten)
        {
            if(root || parentKind!=GroupKind.Object || (!isNull && group?.Kind!=GroupKind.Object))
                throw new InvalidOperationException("Flatten requires an Object child or a null child of an Object parent.");
            if(isNull)
            {
                // No child can be promoted. This is a display omission, not
                // absence in the original snapshot or a new semantic delta.
                Mark(tree.Source,coverage,false);
                return [];
            }
        }
        // Shape conversion changes children, not the existence of a row.
        // On a null side, retain the original scalar; no synthetic entry.
        if (!isNull && rule.Shape == ProjectionShape.AsEntries && group?.Kind != GroupKind.Map)
            throw new InvalidOperationException("AsEntries requires a map.");
        if (!isNull && rule.Shape == ProjectionShape.AsList && group?.Kind != GroupKind.KeyedSequence)
            throw new InvalidOperationException("AsList requires a keyed sequence.");
        Mark(tree.Source,coverage,true);
        if (group is null)
            return [new(tree.Source,origin,root ? [] : [new(origin.Node.Segment,"",origin)],[],null)];
        // Use the actual source-side order for unordered groups too. Alignment
        // enumerates object matches by comparison ID, not source display order.
        var children = new List<(SourceTree Tree, ProjectionRule Rule, int Position, ProjectionOrigin Origin)>(
            Math.Min(tree.Children.Length, group.Children.Length));
        Dictionary<StructureNode,int>? order = null;
        if (group.Layout is null && group.Kind is not (GroupKind.Sequence or GroupKind.KeyedSequence))
        {
            order = new(group.Children.Length, ReferenceEqualityComparer.Instance);
            for (int i = 0; i < group.Children.Length; i++) order.Add(group.Children[i], i);
        }
        bool sorted = true;
        foreach (var child in tree.Children)
        {
            if (Origin(child.Source,side) is not { } item) continue;
            var childRule = rules(item);
            int position = item.Index ?? group.Layout?.Find(((PathSegment.Member)item.Node.Segment).Id)
                ?? order![item.Node];
            sorted &= !childRule.Order.HasValue &&
                (children.Count == 0 || children[^1].Position < position);
            children.Add((child,childRule,position,item));
        }
        if (!sorted)
            children.Sort(static (x,y) =>
            {
                int priority = y.Rule.Order.HasValue.CompareTo(x.Rule.Order.HasValue);
                if (priority != 0) return priority;
                int byOrder = Nullable.Compare(x.Rule.Order,y.Rule.Order);
                return byOrder != 0 ? byOrder : x.Position.CompareTo(y.Position);
            });
        var output=ImmutableArray.CreateBuilder<ProjectedNode>(children.Count);
        foreach(var child in children)
        {
            // A terminal row already has its final position. Avoid a temporary
            // subtree and a second node for WithPosition, including empty groups.
            if (child.Tree.Children.IsEmpty && rule.Shape != ProjectionShape.AsEntries &&
                child.Rule is { Ignore: false, Flatten: false, Shape: ProjectionShape.Original } &&
                child.Tree.Source.DirectChange is not Change.Reordered)
            {
                Mark(child.Tree.Source,coverage,true);
                var item = child.Origin;
                output.Add(new ProjectedNode(child.Tree.Source,item,[new(item.Node.Segment,"",item)],[],
                    output.Count,DisplayKey:rule.DisplayKey ?? (rule.Shape == ProjectionShape.AsList ? ListKey : null)));
                continue;
            }
            foreach(var row in Render(child.Tree,side,rules,coverage,false,group.Kind,child.Rule))
                output.Add(rule.Shape == ProjectionShape.AsEntries
                    ? Entry(row,output.Count) : row.WithPosition(output.Count,
                        rule.DisplayKey ?? (rule.Shape == ProjectionShape.AsList ? ListKey : row.DisplayKey)));
        }
        if (tree.Source.DirectChange is Change.Reordered reorder)
            RecordOrder(coverage![reorder],side,output,reorder);

        var name=root ? ImmutableArray<ProjectionNamePart>.Empty :
            ImmutableArray.Create(new ProjectionNamePart(origin.Node.Segment,"",origin));
        if(rule.Flatten && output.Count!=0)
        {
            // Keep name parts as metadata; localized strings are composed
            // only in Presentation. Flatten blocks retain their order.
            if(!rule.ComposeName) return output.DrainToImmutable();
            var rows=ImmutableArray.CreateBuilder<ProjectedNode>(output.Count);
            foreach(var row in output)
            {
                var parts=ImmutableArray.CreateBuilder<ProjectionNamePart>(row.Name.Length+1);
                parts.AddRange(name);
                for(int i=0;i<row.Name.Length;i++)
                    parts.Add(i==0?row.Name[i] with { Separator=rule.Separator, SeparatorProvider=rule.SeparatorProvider }:row.Name[i]);
                rows.Add(row.WithName(parts.MoveToImmutable()));
            }
            return rows.MoveToImmutable();
        }
        return [new ProjectedNode(tree.Source,origin,name,output.DrainToImmutable(),null,Shape:rule.Shape)];
    }
}
