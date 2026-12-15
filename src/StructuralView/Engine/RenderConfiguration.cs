using System.Globalization;

namespace Immutive.StructuralView.Engine;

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
    public StructureLayout? Layout { get; init; }
    internal ProjectionRules? ColumnRules { get; init; }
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

    internal static (RenderLabelSet, PathFormatConfiguration) Resolve(
        RenderConfiguration? configuration, PresentationContext context)
    {
        RenderLabelSet labelsForOutput;
        if (configuration?.Labels is { } labels)
        {
            labelsForOutput = labels(context.UICulture) ?? throw new ArgumentException("Missing render labels.", nameof(configuration));
            labelsForOutput.Validate();
        }
        else labelsForOutput = RenderLabelSet.FromCulture(context.UICulture);
        var format = configuration?.PathFormat is { } pathFormat
            ? pathFormat(context.UICulture) ?? throw new ArgumentException("Missing path format.", nameof(configuration))
            : new PathFormatConfiguration();
        ArgumentNullException.ThrowIfNull(format.Separator);
        ArgumentNullException.ThrowIfNull(format.SegmentPrefix);
        ArgumentNullException.ThrowIfNull(format.SegmentSuffix);
        return (labelsForOutput, format);
    }
}
