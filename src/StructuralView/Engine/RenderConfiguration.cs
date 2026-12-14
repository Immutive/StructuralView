using System.Globalization;

namespace Immutive.StructuralView.Engine;

/// <summary>表示項目の配置を指定します。</summary>
internal abstract class RenderLayout
{
    private RenderLayout() { }

    /// <summary>項目を表形式で一覧表示します。</summary>
    public sealed class Flat : RenderLayout
    {
        /// <summary>項目名に表示上の祖先を含めます。左右の所属が異なる場合は常に両パスを表示します。</summary>
        public bool UseFullPath { get; init; } = true;
    }

    /// <summary>単一構造は入れ子リスト、比較結果は階層付きの表で表示します。</summary>
    public sealed class Tree : RenderLayout { }

    /// <summary>表示グループごとに表を区切ります。</summary>
    public sealed class Grouped : RenderLayout
    {
        /// <summary>ルートを0とするグループの深さです。1以上を指定します。</summary>
        public int Depth { get; init; } = 1;
    }
}

/// <summary>比較行の左右の値の配置を指定します。</summary>
internal abstract class ComparisonValueLayout
{
    private ComparisonValueLayout() { }

    /// <summary>変更前と変更後を別々の列に表示します。</summary>
    public sealed class SideBySide : ComparisonValueLayout { }

    /// <summary>変更前と変更後を同じ列に表示します。</summary>
    public sealed class Inline : ComparisonValueLayout { }
}

/// <summary>追加・削除・構造変更に伴う部分木の表示範囲を指定します。</summary>
internal abstract class SubtreeExpansion
{
    private SubtreeExpansion() { }

    /// <summary>境界だけを表示します。</summary>
    public sealed class Collapsed : SubtreeExpansion { }

    /// <summary>投影済みの子孫をすべて表示します。</summary>
    public sealed class Expanded : SubtreeExpansion { }

    /// <summary>境界からの元パスの相対深度を制限します。</summary>
    public sealed class DepthLimited : SubtreeExpansion
    {
        /// <summary>1以上の最大深度を指定します。</summary>
        public DepthLimited(int maxDepth)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxDepth, 1);
            MaxDepth = maxDepth;
        }

        /// <summary>境界を0とする最大深度です。</summary>
        public int MaxDepth { get; }
    }
}

/// <summary>表示パスの区切りと各セグメントの装飾を指定します。空文字を指定できます。</summary>
internal sealed class PathFormatConfiguration
{
    /// <summary>セグメント間の区切りです。</summary>
    public string Separator { get; init; } = " / ";
    /// <summary>各セグメントの先頭に付ける文字列です。</summary>
    public string SegmentPrefix { get; init; } = "";
    /// <summary>各セグメントの末尾に付ける文字列です。</summary>
    public string SegmentSuffix { get; init; } = "";

    /// <summary>UIカルチャと PathFormat.プロパティ名 から書式を解決します。nullの結果には既定値を使います。</summary>
    public static PathFormatConfiguration FromCulture(CultureInfo uiCulture,
        Func<string, CultureInfo, string?>? resourceResolver = null)
    {
        ArgumentNullException.ThrowIfNull(uiCulture);
        var culture = CultureInfo.ReadOnly(uiCulture);
        return new()
        {
            Separator = resourceResolver?.Invoke("PathFormat.Separator", culture) ?? " / ",
            SegmentPrefix = resourceResolver?.Invoke("PathFormat.SegmentPrefix", culture) ?? "",
            SegmentSuffix = resourceResolver?.Invoke("PathFormat.SegmentSuffix", culture) ?? ""
        };
    }
}

/// <summary>MarkdownとHTMLに共通の表示設定です。比較専用の設定は単一表示では使用しません。</summary>
internal sealed class RenderConfiguration
{
    /// <summary>既定は単一表示でTree、比較表示でFlatです。</summary>
    internal StructureTableShape TableShape { get; init; }
    public RenderLayout? Layout { get; init; }
    /// <summary>左右の値の配置。既定はSideBySideです。</summary>
    public ComparisonValueLayout? ValueLayout { get; init; }
    /// <summary>変更された部分木の表示範囲。既定はCollapsedです。</summary>
    public SubtreeExpansion? ChangedSubtrees { get; init; }
    /// <summary>比較行の順序を優先する側です。</summary>
    public ComparisonRowOrder RowOrder { get; init; } = ComparisonRowOrder.After;
    /// <summary>単一表示と比較両側の共通表示設定です。</summary>
    public PresentationConfiguration? Presentation { get; init; }
    /// <summary>変更前に共通表示設定を置き換える設定です。</summary>
    public PresentationConfiguration? BeforePresentation { get; init; }
    /// <summary>変更後に共通表示設定を置き換える設定です。</summary>
    public PresentationConfiguration? AfterPresentation { get; init; }
    /// <summary>UIカルチャから出力ごとに一度だけ表示パス書式を解決します。</summary>
    public Func<CultureInfo, PathFormatConfiguration>? PathFormat { get; init; }
    /// <summary>UIカルチャから出力ごとに一度だけ見出しや状態のラベルを解決します。</summary>
    public Func<CultureInfo, RenderLabelSet>? Labels { get; init; }
}
