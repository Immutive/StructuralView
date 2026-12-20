using System.Globalization;

namespace Immutive.StructuralView;

/// <summary>表示の見出しと状態の文言です。未指定の項目は UI カルチャに応じて日本語または英語になります。</summary>
public sealed record StructureLabels
{
    /// <summary>項目名の列です。</summary>
    public string? Item { get; init; }
    /// <summary>グループ表で要素のキーや位置を表す列です。</summary>
    public string? Key { get; init; }
    /// <summary>最上位を表す名前です。</summary>
    public string? Root { get; init; }
    /// <summary>指定した経路を隠した欄です。</summary>
    public string? Hidden { get; init; }
    /// <summary>横持ちの表で表示対象の値がない欄です。</summary>
    public string? NotProjected { get; init; }
    /// <summary>同じ欄で変更前と変更後を区切る文字列です。</summary>
    public string? InlineSeparator { get; init; }
    /// <summary>追加や削除などで子の表示を省いた場合の注記です。</summary>
    public string? Collapsed { get; init; }
    /// <summary>単一の入力を表示する値の列です。</summary>
    public string? Value { get; init; }
    /// <summary>変更前の列です。</summary>
    public string? Before { get; init; }
    /// <summary>変更後の列です。</summary>
    public string? After { get; init; }
    /// <summary>判定の列です。</summary>
    public string? Change { get; init; }
    /// <summary>追加の判定です。</summary>
    public string? Added { get; init; }
    /// <summary>削除の判定です。</summary>
    public string? Removed { get; init; }
    /// <summary>変更の判定です。</summary>
    public string? Modified { get; init; }
    /// <summary>並べ替えの判定です。</summary>
    public string? Reordered { get; init; }
    /// <summary>変更のない行の判定です。</summary>
    public string? Unchanged { get; init; }
    /// <summary>変更前後の値が同じ表示になったときの注記です。</summary>
    public string? DisplayCollision { get; init; }
    /// <summary>子を持つグループです。</summary>
    public string? Group { get; init; }
    /// <summary>空のグループです。</summary>
    public string? EmptyGroup { get; init; }
    /// <summary>取得した null です。</summary>
    public string? Null { get; init; }
    /// <summary>取得した空文字列です。</summary>
    public string? EmptyString { get; init; }
    /// <summary>一方の入力に対応する行がないときの表示です。</summary>
    public string? Missing { get; init; }
    /// <summary>変更がない場合のメッセージです。</summary>
    public string? NoChanges { get; init; }
    /// <summary>表示できる行がない場合のメッセージです。</summary>
    public string? NoVisibleRows { get; init; }
    /// <summary>非表示の変更件数を引数 {0} とする書式です。</summary>
    public string? HiddenChangesFormat { get; init; }

    /// <summary>折りたたみにより表示できない変更件数を引数 {0} とする書式です。</summary>
    public string? CollapsedEventsFormat { get; init; }
    /// <summary>一部を表示した変更件数を引数 {0} とする書式です。</summary>
    public string? PartiallyVisibleChangesFormat { get; init; }
    /// <summary>対応する表示位置がない変更件数を引数 {0} とする書式です。</summary>
    public string? UnrepresentedChangesFormat { get; init; }
    /// <summary>表示パスが変わったときの書式です。{0} と {1} は変更前の見出しとパス、{2} と {3} は変更後の見出しとパスです。</summary>
    public string? PathTransitionFormat { get; init; }
    /// <summary>優先する側に対応する項目がない場合の書式です。{0} は反対側の見出し、{1} はその表示パスです。</summary>
    public string? OtherPathFormat { get; init; }
    /// <summary>個別に指定されていない文言を「RenderLabels.プロパティ名」または編集 UI の「EditorLabels.項目名」と UI カルチャから取得します。null を返すと既定の文言を使います。</summary>
    public Func<string, CultureInfo, string?>? ResourceResolver { get; init; }
}
