using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>一つの変更が画面に表れている範囲です。</summary>
public enum StructureChangeVisibility
{
    /// <summary>変更を確認できません。</summary>
    Hidden,
    /// <summary>変更の一部が表示されています。</summary>
    PartiallyVisible,
    /// <summary>変更の全体が表示されています。</summary>
    Visible
}

/// <summary>比較で検出した一つの変更と左右の表示項目の対応です。</summary>
public sealed class StructureDisplayChange
{
    internal StructureDisplayChange(StructureChange change, E.ProjectionVisibility visibility)
    {
        Change = change;
        Visibility = visibility switch
        {
            E.ProjectionVisibility.Hidden => StructureChangeVisibility.Hidden,
            E.ProjectionVisibility.PartiallyVisible => StructureChangeVisibility.PartiallyVisible,
            E.ProjectionVisibility.Visible => StructureChangeVisibility.Visible,
            _ => throw new InvalidOperationException("Unknown change visibility.")
        };
    }

    /// <summary>元の比較結果に含まれる変更です。非表示の値を含む場合があります。</summary>
    public StructureChange Change { get; }
    /// <summary>この変更の表示状態です。項目自体が残っても並べ替えが見えない場合があります。</summary>
    public StructureChangeVisibility Visibility { get; }
    /// <summary>変更箇所を直接表す変更前の表示項目です。追加や非表示などで該当しない場合は null です。</summary>
    public StructureDisplayNode? Before { get; internal set; }
    /// <summary>変更箇所を直接表す変更後の表示項目です。削除や非表示などで該当しない場合は null です。</summary>
    public StructureDisplayNode? After { get; internal set; }
}

/// <summary>左右の表示ツリーです。件数は比較が検出した変更を単位とします。</summary>
public sealed partial class StructureDisplayComparison
{
    private readonly E.ProjectedComparison comparison;
    private readonly bool fullyPaired;
    private readonly Dictionary<E.ProjectedNode, DisplayTreeBuilder.Item> visible;

    internal StructureDisplayComparison(E.ProjectedComparison comparison, IEnumerable<StructureChange> changes,
        DisplayTreeBuilder left, DisplayTreeBuilder right)
    {
        this.comparison = comparison;
        var before = left.Configuration.BeforePresentation ?? left.Configuration.Presentation;
        var after = right.Configuration.AfterPresentation ?? right.Configuration.Presentation;
        // 表示順やキーの文字列では区別できない変更も、元の変更の参照で関連付ける。
        var byChange = new Dictionary<E.Change, StructureDisplayChange>(comparison.Changes.Count,
            ReferenceEqualityComparer.Instance);
        var entries = new StructureDisplayChange[comparison.Changes.Count];
        int index = 0;
        foreach (var change in changes)
        {
            var (source, visibility) = comparison.Changes[index];
            var entry = new StructureDisplayChange(change, visibility);
            entries[index++] = entry;
            byChange.Add(source, entry);
        }
        Changes = Array.AsReadOnly(entries);

        // 自作画面では追加・削除した項目の中身もたどれる。件数は元の変更単位で数える。
        var rows = E.ProjectionTraversal.EnumerateRows(comparison).ToArray();
        var summary = E.RenderEventSummary.Create(comparison, rows);
        HiddenChangeCount = summary.Hidden;
        PartiallyVisibleChangeCount = summary.Partial;
        UnrepresentedChangeCount = summary.UnrepresentedVisible;
        int pairs = rows.Count(row => row.Before is not null && row.After is not null);
        fullyPaired = pairs == rows.Length;
        visible = new(rows.Length + pairs);
        foreach (var pair in rows)
        {
            var cells = E.RenderCellPair.From(pair, left.Context, before, after, right.Context);
            var source = (pair.After ?? pair.Before)!.Source;
            var related = source.RelatedChange is { } change ? byChange[change] : null;
            var status = left.Labels.Status(pair, cells, collapsed: false);
            if (pair.Before is { } l) visible.Add(l, new(cells.Before, status, cells.HasDisplayCollision, related));
            if (pair.After is { } r)
            {
                if (!ReferenceEquals(left, right)) status = right.Labels.Status(pair, cells, collapsed: false);
                visible.Add(r, new(cells.After, status, cells.HasDisplayCollision, related));
            }
        }

        // 照合順と表示順は異なる場合がある。左右の親子関係はそれぞれの元の投影から得る。
        Before = left.Build(comparison.Before, before, visible);
        After = right.Build(comparison.After, after, visible);
        foreach (var pair in rows)
        {
            var l = pair.Before is { } b ? visible[b] : null;
            var r = pair.After is { } a ? visible[a] : null;
            if (l is not null) l.Counterpart = r?.Result;
            if (r is not null) r.Counterpart = l?.Result;
            if (l?.Result?.DirectChange is { } previous) previous.Before = l.Result;
            if (r?.Result?.DirectChange is { } current) current.After = r.Result;
        }
    }

    /// <summary>変更前の表示です。</summary>
    public StructureDisplayTree Before { get; }
    /// <summary>変更後の表示です。</summary>
    public StructureDisplayTree After { get; }
    /// <summary>非表示も含む全変更と表示状態を、元の比較順で返します。</summary>
    public IReadOnlyList<StructureDisplayChange> Changes { get; }
    /// <summary>元の変更総数です。</summary>
    public int ChangeCount => Changes.Count;
    /// <summary>表示から除外された変更の数です。</summary>
    public int HiddenChangeCount { get; }
    /// <summary>一部のみ表示された変更の数です。</summary>
    public int PartiallyVisibleChangeCount { get; }
    /// <summary>表示対象のうち、平坦化などにより直接対応する項目を持たない変更の数です。</summary>
    public int UnrepresentedChangeCount { get; }

    /// <summary>この画面の反対側で対応する項目です。片側だけの項目や別の画面の項目では null です。</summary>
    public StructureDisplayNode? GetCounterpart(StructureDisplayNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return visible.GetValueOrDefault(node.Inner)?.Counterpart;
    }

    /// <summary>表示前の左右のどちらかの項目を取得します。非表示でも元の比較にあれば取得できます。</summary>
    /// <remarks>片側だけにある項目の反対側や、別の画面の項目では null です。</remarks>
    public StructureNode? GetSourceNode(StructureDisplayNode node, StructureSide side)
    {
        var source = FindSource(node, side);
        if (source is null) return null;
        if (side == StructureSide.Before)
            return source.Before is { } before ? new(before, source.BeforePath!) : null;
        return source.After is { } after ? new(after, source.AfterPath!) : null;
    }

    /// <summary>指定した側の元の一覧での位置です。非表示でも取得でき、位置がない場合は null です。</summary>
    public int? GetSourceIndex(StructureDisplayNode node, StructureSide side)
    {
        var source = FindSource(node, side);
        return side == StructureSide.Before ? source?.BeforeIndex : source?.AfterIndex;
    }

    private E.ProjectionSource? FindSource(StructureDisplayNode node, StructureSide side)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (side is not (StructureSide.Before or StructureSide.After))
            throw new ArgumentOutOfRangeException(nameof(side));
        return visible.ContainsKey(node.Inner) ? node.Inner.Source : null;
    }

    /// <summary>左右の項目を対応付け、優先側の表示順で列挙します。表示にない側は null です。</summary>
    /// <remarks>反対側だけにある項目は、その側で次に対応する項目の直前、続く対応がなければ末尾に置きます。</remarks>
    public IEnumerable<(StructureDisplayNode? Before, StructureDisplayNode? After)> EnumeratePairs(
        StructureComparisonOrder order = StructureComparisonOrder.After) => Enumerate(order switch
    {
        StructureComparisonOrder.After => E.ComparisonRowOrder.After,
        StructureComparisonOrder.Before => E.ComparisonRowOrder.Before,
        _ => throw new ArgumentOutOfRangeException(nameof(order))
    });

    private IEnumerable<(StructureDisplayNode? Before, StructureDisplayNode? After)> Enumerate(E.ComparisonRowOrder order)
    {
        // Only one-sided rows require insertion relative to the next match.
        if (fullyPaired)
        {
            bool after = order == E.ComparisonRowOrder.After;
            foreach (var node in (after ? After : Before).EnumerateNodes())
            {
                var peer = visible[node.Inner].Counterpart;
                yield return after ? (peer, node) : (node, peer);
            }
            yield break;
        }
        foreach (var pair in E.ProjectionTraversal.EnumerateRows(comparison, order))
            yield return (pair.Before is { } b ? visible[b].Result : null,
                          pair.After is { } a ? visible[a].Result : null);
    }
}
