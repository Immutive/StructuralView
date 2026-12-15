using System.Globalization;
using System.Text;

namespace Immutive.StructuralView.Engine;

/// <summary>出力の見出し・状態・注記をまとめた不変のラベル集合です。既定は英語です。</summary>
internal sealed record RenderLabelSet
{
    /// <summary>項目</summary>
    public string Item { get; init; } = "Item";

    /// <summary>キー</summary>
    public string Key { get; init; } = "Key";

    /// <summary>同じ列に表示する左右の値の区切り</summary>
    public string InlineSeparator { get; init; } = "→";

    /// <summary>値</summary>
    public string Value { get; init; } = "Value";

    /// <summary>変更前</summary>
    public string Before { get; init; } = "Before";

    /// <summary>変更後</summary>
    public string After { get; init; } = "After";

    /// <summary>差分</summary>
    public string Change { get; init; } = "Change";

    /// <summary>追加</summary>
    public string Added { get; init; } = "Added";

    /// <summary>削除</summary>
    public string Removed { get; init; } = "Removed";

    /// <summary>変更</summary>
    public string Modified { get; init; } = "Modified";

    /// <summary>順序変更</summary>
    public string Reordered { get; init; } = "Reordered";

    /// <summary>変更なし</summary>
    public string Unchanged { get; init; } = "Unchanged";

    /// <summary>ルート</summary>
    public string Root { get; init; } = "Root";

    /// <summary>グループ</summary>
    public string Group { get; init; } = "Group";

    /// <summary>空グループ</summary>
    public string EmptyGroup { get; init; } = "Empty group";

    /// <summary>null</summary>
    public string Null { get; init; } = "Null";

    /// <summary>空文字列</summary>
    public string EmptyString { get; init; } = "Empty string";

    /// <summary>欠損</summary>
    public string Missing { get; init; } = "Missing";

    /// <summary>非表示</summary>
    public string Hidden { get; init; } = "Hidden";

    /// <summary>未投影</summary>
    public string NotProjected { get; init; } = "Not projected";

    /// <summary>省略</summary>
    public string Collapsed { get; init; } = "collapsed";

    /// <summary>表示値一致</summary>
    public string DisplayCollision { get; init; } = "same display";

    /// <summary>変更はありません。</summary>
    public string NoChanges { get; init; } = "No changes.";

    /// <summary>表示可能な行はありません。</summary>
    public string NoVisibleRows { get; init; } = "No visible rows.";

    /// <summary>省略した差分は{0}件です。 の件数書式</summary>
    public string CollapsedEventsFormat { get; init; } = "Collapsed events: {0}";

    /// <summary>非表示の差分は{0}件です。 の件数書式</summary>
    public string HiddenChangesFormat { get; init; } = "Hidden changes: {0}";

    /// <summary>一部表示の差分は{0}件です。 の件数書式</summary>
    public string PartiallyVisibleChangesFormat { get; init; } = "Partially visible changes: {0}";

    /// <summary>対応する行がない差分は{0}件です。 の件数書式</summary>
    public string UnrepresentedChangesFormat { get; init; } = "Unrepresented changes: {0}";

    /// <summary>変更前のラベル、パス、変更後のラベル、パスを引数0～3とする書式</summary>
    public string PathTransitionFormat { get; init; } = "{0}: {1} → {2}: {3}";

    /// <summary>非優先側だけにある行の側ラベルと表示パスを引数0、1とする書式です。</summary>
    public string OtherPathFormat { get; init; } = "{0}: {1}";

    internal string Status(ComparisonRow row, RenderCellPair pair, bool collapsed)
    {
        var direct = row.After?.DirectChange ?? row.Before?.DirectChange;
        var source = (row.After ?? row.Before)!;
        string status = direct switch
        {
            Engine.Change.Added => Added,
            Engine.Change.Removed => Removed,
            Engine.Change.Modified => Modified,
            Engine.Change.Reordered => Reordered,
            _ when source.Source.RelatedChange is null && source.Role == ProjectionRole.Node
                => Unchanged,
            _ => ""
        };
        if (pair.HasDisplayCollision) status += $" ({DisplayCollision})";
        if (collapsed) status += $" ({Collapsed})";
        return status;
    }

    internal string StateLabel(RenderCellKind kind) => kind switch
    {
        RenderCellKind.Null => Null,
        RenderCellKind.EmptyString => EmptyString,
        RenderCellKind.Group => Group,
        RenderCellKind.EmptyGroup => EmptyGroup,
        RenderCellKind.Missing => Missing,
        RenderCellKind.NotProjected => NotProjected,
        _ => throw new InvalidOperationException("Unknown render state.")
    };

    /// <summary>RenderLabels.プロパティ名のキーとUIカルチャで解決し、未指定は日本語または英語で補います。</summary>
    public static RenderLabelSet FromCulture(CultureInfo uiCulture, Func<string, CultureInfo, string?>? resourceResolver = null)
    {
        ArgumentNullException.ThrowIfNull(uiCulture);
        var culture = CultureInfo.ReadOnly(uiCulture);
        bool japanese = culture.TwoLetterISOLanguageName == "ja";
        string Resolve(string key, string ja, string en) =>
            resourceResolver?.Invoke("RenderLabels." + key, culture) ?? (japanese ? ja : en);
        var result = new RenderLabelSet
        {
            Item = Resolve(nameof(Item), "項目", "Item"),
            Key = Resolve(nameof(Key), "キー", "Key"),
            InlineSeparator = Resolve(nameof(InlineSeparator), "→", "→"),
            Value = Resolve(nameof(Value), "値", "Value"),
            Before = Resolve(nameof(Before), "変更前", "Before"),
            After = Resolve(nameof(After), "変更後", "After"),
            Change = Resolve(nameof(Change), "差分", "Change"),
            Added = Resolve(nameof(Added), "追加", "Added"),
            Removed = Resolve(nameof(Removed), "削除", "Removed"),
            Modified = Resolve(nameof(Modified), "変更", "Modified"),
            Reordered = Resolve(nameof(Reordered), "順序変更", "Reordered"),
            Unchanged = Resolve(nameof(Unchanged), "変更なし", "Unchanged"),
            Root = Resolve(nameof(Root), "ルート", "Root"),
            Group = Resolve(nameof(Group), "グループ", "Group"),
            EmptyGroup = Resolve(nameof(EmptyGroup), "空グループ", "Empty group"),
            Null = Resolve(nameof(Null), "null", "Null"),
            EmptyString = Resolve(nameof(EmptyString), "空文字列", "Empty string"),
            Missing = Resolve(nameof(Missing), "欠損", "Missing"),
            Hidden = Resolve(nameof(Hidden), "非表示", "Hidden"),
            NotProjected = Resolve(nameof(NotProjected), "未投影", "Not projected"),
            Collapsed = Resolve(nameof(Collapsed), "省略", "collapsed"),
            DisplayCollision = Resolve(nameof(DisplayCollision), "表示値一致", "same display"),
            NoChanges = Resolve(nameof(NoChanges), "変更はありません。", "No changes."),
            NoVisibleRows = Resolve(nameof(NoVisibleRows), "表示可能な行はありません。", "No visible rows."),
            CollapsedEventsFormat = Resolve(nameof(CollapsedEventsFormat), "省略した差分は{0}件です。", "Collapsed events: {0}"),
            HiddenChangesFormat = Resolve(nameof(HiddenChangesFormat), "非表示の差分は{0}件です。", "Hidden changes: {0}"),
            PartiallyVisibleChangesFormat = Resolve(nameof(PartiallyVisibleChangesFormat), "一部表示の差分は{0}件です。", "Partially visible changes: {0}"),
            UnrepresentedChangesFormat = Resolve(nameof(UnrepresentedChangesFormat), "対応する行がない差分は{0}件です。", "Unrepresented changes: {0}"),
            OtherPathFormat = Resolve(nameof(OtherPathFormat), "{0}：{1}", "{0}: {1}"),
            PathTransitionFormat = Resolve(nameof(PathTransitionFormat), "{0}：{1} → {2}：{3}", "{0}: {1} → {2}: {3}"),
        };
        result.Validate();
        return result;
    }

    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Item);
        ArgumentException.ThrowIfNullOrWhiteSpace(Key);
        ArgumentException.ThrowIfNullOrWhiteSpace(InlineSeparator);
        ArgumentException.ThrowIfNullOrWhiteSpace(Value);
        ArgumentException.ThrowIfNullOrWhiteSpace(Before);
        ArgumentException.ThrowIfNullOrWhiteSpace(After);
        ArgumentException.ThrowIfNullOrWhiteSpace(Change);
        ArgumentException.ThrowIfNullOrWhiteSpace(Added);
        ArgumentException.ThrowIfNullOrWhiteSpace(Removed);
        ArgumentException.ThrowIfNullOrWhiteSpace(Modified);
        ArgumentException.ThrowIfNullOrWhiteSpace(Reordered);
        ArgumentException.ThrowIfNullOrWhiteSpace(Unchanged);
        ArgumentException.ThrowIfNullOrWhiteSpace(Root);
        ArgumentException.ThrowIfNullOrWhiteSpace(Group);
        ArgumentException.ThrowIfNullOrWhiteSpace(EmptyGroup);
        ArgumentException.ThrowIfNullOrWhiteSpace(Null);
        ArgumentException.ThrowIfNullOrWhiteSpace(EmptyString);
        ArgumentException.ThrowIfNullOrWhiteSpace(Missing);
        ArgumentException.ThrowIfNullOrWhiteSpace(Hidden);
        ArgumentException.ThrowIfNullOrWhiteSpace(NotProjected);
        ArgumentException.ThrowIfNullOrWhiteSpace(Collapsed);
        ArgumentException.ThrowIfNullOrWhiteSpace(DisplayCollision);
        ArgumentException.ThrowIfNullOrWhiteSpace(NoChanges);
        ArgumentException.ThrowIfNullOrWhiteSpace(NoVisibleRows);
        ValidateCount(CollapsedEventsFormat);
        ValidateCount(HiddenChangesFormat);
        ValidateCount(PartiallyVisibleChangesFormat);
        ValidateCount(UnrepresentedChangesFormat);
        ValidatePath(PathTransitionFormat, [new(), new(), new(), new()]);
        ValidatePath(OtherPathFormat, [new(), new()]);
    }

    private static void ValidatePath(string text, Placeholder[] placeholders)
    {
        string.Format(CultureInfo.InvariantCulture, text, (object[])placeholders);
        if (placeholders.Any(p => !p.Used))
            throw new FormatException("Path translation requires every label and path.");
    }

    private static void ValidateCount(string text)
    {
        var format = CompositeFormat.Parse(text);
        if (format.MinimumArgumentCount != 1) throw new FormatException("Expected a single count placeholder.");
        string.Format(CultureInfo.InvariantCulture, format, 1);
    }

    // Let composite formatting handle escaped braces, reordered arguments and alignment.
    private sealed class Placeholder
    {
        internal bool Used { get; private set; }
        public override string ToString()
        {
            Used = true;
            return string.Empty;
        }
    }
}
