using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

public sealed partial class StructureTree
{
    /// <summary>画面用のツリーを作り、表示対象の項目を表示順に書式化します。</summary>
    public StructureDisplayTree ForDisplay(StructureStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        var projected = E.ProjectionTransform.Project(root.Value, style.Projection());
        var configuration = style.Configuration(presentation);
        return new DisplayTreeBuilder(style.Context(), configuration).Build(projected, configuration.Presentation);
    }
}

public sealed partial class StructureComparison
{
    /// <summary>比較で照合した項目の対応を保ちながら、左右の表示ツリーを作ります。</summary>
    public StructureDisplayComparison ForDisplay(StructureStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        var projected = E.ProjectionTransform.Project(inner, style.Projection(), style.DifferencesOnly);
        return new(projected, style.Context(), style.Configuration(presentation, comparison: true));
    }
}

/// <summary>表示順と書式を適用した読み取り専用のツリーです。</summary>
public readonly struct StructureDisplayTree
{
    internal StructureDisplayTree(StructureDisplayNode? root) => Root = root;

    /// <summary>表示上のルートです。ルート自体が非表示なら null です。</summary>
    public StructureDisplayNode? Root { get; }

    /// <summary>表示される単一値のノードを、画面の上から順に列挙します。</summary>
    public IEnumerable<StructureDisplayNode> Values
    {
        get
        {
            if (Root is not { } root) yield break;
            if (root.Kind == StructureNodeKind.Scalar) yield return root;
            if (root.Children.Count == 0) yield break;

            // 兄弟の数にかかわらず、各階層で次に読む位置だけを保持する。
            var stack = new Stack<(IReadOnlyList<StructureDisplayNode> Nodes, int Index)>();
            stack.Push((root.Children, 0));
            while (stack.TryPop(out var frame))
            {
                var node = frame.Nodes[frame.Index];
                if (frame.Index + 1 < frame.Nodes.Count) stack.Push((frame.Nodes, frame.Index + 1));
                if (node.Kind == StructureNodeKind.Scalar) yield return node;
                else if (node.Children.Count > 0) stack.Push((node.Children, 0));
            }
        }
    }
}

/// <summary>画面に表示する項目です。文言はプレーンテキストです。</summary>
public sealed class StructureDisplayNode
{
    private readonly E.StructurePath source;
    private StructurePath? path;

    internal StructureDisplayNode(E.ProjectedNode node, string name, string path, E.RenderCell cell,
        E.RenderLabelSet labels, string status, List<StructureDisplayNode>? children)
    {
        source = node.Origin.Path;
        Name = name;
        DisplayPath = path;
        Kind = cell.Kind is E.RenderCellKind.Group or E.RenderCellKind.EmptyGroup
            ? StructureNodeKind.Group : StructureNodeKind.Scalar;
        IsNull = cell.Kind is E.RenderCellKind.Null;
        IsEmptyString = cell.Kind is E.RenderCellKind.EmptyString;
        Text = cell.Text ?? "";
        if (cell.Kind != E.RenderCellKind.Value)
        {
            var state = labels.StateLabel(cell.Kind);
            Text = Text.Length == 0 ? state : $"{Text} ({state})";
        }
        ChangeKind = node.DirectChange is { } change ? StructureChange.KindOf(change) : null;
        Status = status;
        Children = children is null ? Array.Empty<StructureDisplayNode>() : children.AsReadOnly();
    }

    /// <summary>表示変換前の位置です。実際のキー値が含まれます。</summary>
    public StructurePath GetSourcePath() => Volatile.Read(ref path)
        ?? LazyInitializer.EnsureInitialized(ref path, () => new(source));
    /// <summary>この階層の表示名です。</summary>
    public string Name { get; }
    /// <summary>表示上の親から組み立てた経路です。</summary>
    public string DisplayPath { get; }
    /// <summary>画面上の単一値またはグループです。</summary>
    public StructureNodeKind Kind { get; }
    /// <summary>単一値が null のとき true です。書式が同じでも空文字と区別できます。</summary>
    public bool IsNull { get; }
    /// <summary>単一値が空文字のとき true です。</summary>
    public bool IsEmptyString { get; }
    /// <summary>書式適用後の値と状態の文言です。</summary>
    public string Text { get; }
    /// <summary>この項目自体に発生した変更です。</summary>
    public StructureChangeKind? ChangeKind { get; }
    /// <summary>比較での判定と注記です。単一入力の場合は空文字列です。</summary>
    public string Status { get; }
    /// <summary>表示上の子項目です。</summary>
    public IReadOnlyList<StructureDisplayNode> Children { get; }
}

/// <summary>左右の表示ツリーです。件数は比較が検出した変更を単位とします。</summary>
public sealed class StructureDisplayComparison
{
    private readonly Dictionary<StructureDisplayNode, StructureDisplayNode> peers = new();

    internal StructureDisplayComparison(E.ProjectedComparison comparison, E.PresentationContext context,
        E.RenderConfiguration configuration)
    {
        var builder = new DisplayTreeBuilder(context, configuration);
        var before = configuration.BeforePresentation ?? configuration.Presentation;
        var after = configuration.AfterPresentation ?? configuration.Presentation;
        // 自作画面では追加・削除した項目の中身もたどれる。件数は元の変更単位で数える。
        var rows = E.ProjectionTraversal.EnumerateRows(comparison).ToArray();
        var summary = E.RenderEventSummary.Create(comparison, rows);
        ChangeCount = summary.Total;
        HiddenChangeCount = summary.Hidden;
        PartiallyVisibleChangeCount = summary.Partial;
        UnrepresentedChangeCount = summary.UnrepresentedVisible;
        int pairs = rows.Count(row => row.Before is not null && row.After is not null);
        var visible = new Dictionary<E.ProjectedNode, DisplayTreeBuilder.Item>(rows.Length + pairs);
        peers.EnsureCapacity(2 * pairs);
        foreach (var pair in rows)
        {
            var cells = E.RenderCellPair.From(pair, context, before, after);
            var status = builder.Labels.Status(pair, cells, collapsed: false);
            if (pair.Before is { } left) visible.Add(left, new(cells.Before, status));
            if (pair.After is { } right) visible.Add(right, new(cells.After, status));
        }

        // 照合順と表示順は異なる場合がある。左右の親子関係はそれぞれの元の投影から得る。
        Before = builder.Build(comparison.Before, before, visible);
        After = builder.Build(comparison.After, after, visible);
        foreach (var pair in rows)
        {
            if (pair.Before is null || pair.After is null) continue;
            var left = visible[pair.Before].Result!;
            var right = visible[pair.After].Result!;
            peers.Add(left, right);
            peers.Add(right, left);
        }
    }

    /// <summary>変更前の表示です。</summary>
    public StructureDisplayTree Before { get; }
    /// <summary>変更後の表示です。</summary>
    public StructureDisplayTree After { get; }
    /// <summary>元の変更総数です。</summary>
    public int ChangeCount { get; }
    /// <summary>表示から除外された変更の数です。</summary>
    public int HiddenChangeCount { get; }
    /// <summary>一部のみ表示された変更の数です。</summary>
    public int PartiallyVisibleChangeCount { get; }
    /// <summary>表示対象のうち、平坦化などにより直接対応する項目を持たない変更の数です。</summary>
    public int UnrepresentedChangeCount { get; }
    /// <summary>この画面の反対側で対応する項目です。片側だけの項目や別の画面の項目では null です。</summary>
    public StructureDisplayNode? GetCounterpart(StructureDisplayNode node) => peers.GetValueOrDefault(node);
}

internal sealed class DisplayTreeBuilder
{
    private readonly E.PresentationContext context;
    private readonly E.PathFormatConfiguration pathFormat;
    internal DisplayTreeBuilder(E.PresentationContext context, E.RenderConfiguration configuration)
    {
        this.context = context;
        (Labels, pathFormat) = E.RenderConfiguration.Resolve(configuration, context);
    }

    internal sealed class Item(E.RenderCell cell, string status)
    {
        internal E.RenderCell Cell => cell;
        internal string Status => status;
        internal StructureDisplayNode? Result { get; set; }
    }

    internal E.RenderLabelSet Labels { get; }

    internal StructureDisplayTree Build(E.ProjectedNode? root, E.PresentationConfiguration? presentation,
        Dictionary<E.ProjectedNode, Item>? visible = null)
    {
        if (root is null) return default;
        var paths = new E.RenderPaths(context, presentation, Labels, pathFormat);
        var cursor = new E.RenderPathIndex.Cursor();
        var branch = new List<List<StructureDisplayNode>?>();
        StructureDisplayNode? result = null;
        foreach (var (node, depth) in E.ProjectionTraversal.EnumerateRows(root))
        {
            var item = visible?[node];
            var entry = cursor.MoveTo(node, depth);
            var cell = item?.Cell ?? E.RenderCell.From(node, node.Origin.Node, context, presentation);
            var children = node.ChildCount > 0 ? new List<StructureDisplayNode>(node.ChildCount) : null;
            var output = new StructureDisplayNode(node, paths.Path(entry, depth), paths.Path(entry), cell,
                Labels, item?.Status ?? "", children);
            if (item is not null) item.Result = output;
            if (depth == 0) result = output;
            else branch[depth - 1]!.Add(output);
            if (branch.Count == depth) branch.Add(children);
            else branch[depth] = children;
        }
        return new(result);
    }
}
