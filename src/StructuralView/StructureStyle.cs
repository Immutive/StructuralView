using System.Globalization;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>表示する項目の配置です。</summary>
public enum StructureLayout
{
    /// <summary>単一結果はツリー、比較結果は表です。</summary>
    Auto,
    /// <summary>全項目を一つの表に表示します。</summary>
    Flat,
    /// <summary>階層を保って表示します。</summary>
    Tree,
    /// <summary>グループごとに表を分けます。</summary>
    Grouped
}

/// <summary>表の中で各項目を並べる方向です。</summary>
public enum StructureTableShape
{
    /// <summary>表示する階層に従って項目名またはパスを使います。</summary>
    Default,
    /// <summary>キーと項目を分け、項目を縦に並べて値を示します。</summary>
    Long,
    /// <summary>繰り返しの各要素を 1 行、項目を列にします。</summary>
    Wide
}

/// <summary>表示の言語・書式・配置です。元の値と差分は変えません。</summary>
/// <remarks>
/// 書式の優先順位は元の経路、メンバー、宣言型、ビューの項目書式、数値の共通書式です。
/// 同じ範囲では左右別の書式を優先します。個別の書式が null を返した場合は既定の表示に戻ります。
/// </remarks>
public sealed partial record StructureStyle
{
    /// <summary>値の表示カルチャです。</summary>
    public CultureInfo Culture { get; init => field = CultureInfo.ReadOnly(value); } = CultureInfo.ReadOnly(CultureInfo.CurrentCulture);
    /// <summary>項目名と見出しの表示言語です。</summary>
    public CultureInfo UICulture { get; init => field = CultureInfo.ReadOnly(value); } = CultureInfo.ReadOnly(CultureInfo.CurrentUICulture);
    /// <summary>定義や属性で指定した項目名、書式、表示順を使います。</summary>
    public bool UseDefaults { get; init; } = true;
    /// <summary>数値、数値を含む帳票値、数値キーの表示書式です。項目固有の書式を優先し、nullでは元の定義を使います。</summary>
    public string? NumberFormat { get; init; }
    /// <summary>項目の配置です。</summary>
    public StructureLayout Layout { get; init; }
    /// <summary>表の項目の並べ方です。ツリーには影響しません。</summary>
    public StructureTableShape TableShape { get; init; }
    /// <summary>表の項目名に親の名前を含めます。左右で表示パスが異なる場合は常に両方を表示します。</summary>
    public bool UseFullPath { get; init; } = true;
    /// <summary>親と子の表示名の区切りです。空文字も指定できます。</summary>
    public string PathSeparator { get; init; } = " / ";
    /// <summary>表示パスの各要素の先頭に付ける文字です。</summary>
    public string SegmentPrefix { get; init; } = "";
    /// <summary>表示パスの各要素の末尾に付ける文字です。</summary>
    public string SegmentSuffix { get; init; } = "";
    /// <summary>列見出しや判定の文言を個別に指定します。</summary>
    public StructureLabels? Labels { get; init; }
    /// <summary>比較結果に差分に関連する行だけを表示します。</summary>
    public bool DifferencesOnly { get; init; } = true;
    /// <summary>比較後に表示から隠す位置です。元のChangesには影響しません。</summary>
    public IReadOnlyList<StructurePath> HiddenPaths
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = Array.AsReadOnly(value.ToArray());
        }
    } = Array.Empty<StructurePath>();

    internal E.PresentationContext Context() => new(Culture, UICulture);

    internal E.ProjectionConfiguration? Projection()
    {
        if (UseDefaults && ProjectionRules.Members.IsEmpty && ProjectionRules.Paths.IsEmpty && HiddenPaths.Count == 0)
            return null;
        var paths = ProjectionRules.Paths;
        foreach (var path in HiddenPaths)
        {
            ArgumentNullException.ThrowIfNull(path);
            var local = paths.GetValueOrDefault(path.Inner) ?? new E.ProjectionOverride();
            paths = paths.SetItem(path.Inner, local with { Ignore = true });
        }
        return new(ProjectionRules with { Paths = paths, UseDefaults = UseDefaults, UseMemberIds = true });
    }

    internal E.RenderConfiguration Configuration(E.PresentationConfiguration? defaults = null, bool comparison = false)
    {
        bool configured = !Presentation.Types.IsEmpty || !Presentation.Members.IsEmpty || !Presentation.Paths.IsEmpty;
        defaults ??= E.PresentationConfiguration.Empty;
        var presentation = !configured && UseDefaults && NumberFormat is null ? defaults :
            new E.PresentationConfiguration(Presentation with
            {
                UseDefaults = UseDefaults, UseMemberIds = true, NumberFormat = NumberFormat,
                FieldFormatter = UseDefaults ? defaults.Rules.FieldFormatter : null
            });
        return new()
        {
            TableShape = TableShape switch
            {
                StructureTableShape.Default or StructureTableShape.Long or StructureTableShape.Wide =>
                    Layout == StructureLayout.Tree ? StructureTableShape.Default : TableShape,
                _ => throw new ArgumentOutOfRangeException(nameof(TableShape))
            },
            Layout = Layout switch
            {
                StructureLayout.Auto when !comparison && TableShape == StructureTableShape.Default => null,
                StructureLayout.Auto or StructureLayout.Flat => new E.RenderLayout.Flat { UseFullPath = UseFullPath },
                StructureLayout.Tree => new E.RenderLayout.Tree(),
                StructureLayout.Grouped => new E.RenderLayout.Grouped(),
                _ => throw new ArgumentOutOfRangeException(nameof(Layout))
            },
            PathFormat = PathSeparator == " / " && SegmentPrefix == "" && SegmentSuffix == "" ? null :
                _ => new() { Separator = PathSeparator, SegmentPrefix = SegmentPrefix, SegmentSuffix = SegmentSuffix },
            Labels = Labels is null ? null : Labels.Resolve,
            Presentation = presentation,
            BeforePresentation = comparison && configured ? new(presentation.Rules with { Side = E.ProjectionSide.Before }) : null,
            AfterPresentation = comparison && configured ? new(presentation.Rules with { Side = E.ProjectionSide.After }) : null
        };
    }
}
