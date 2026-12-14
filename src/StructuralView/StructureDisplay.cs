using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>自作の画面に渡す、表示順と書式が確定した行と注記です。</summary>
public sealed class StructureDisplay<TRow>
{
    internal StructureDisplay(List<TRow> rows, List<string> notes) => (Rows, Notes) = (rows.AsReadOnly(), notes.AsReadOnly());

    /// <summary>表示対象の行です。差分の件数とは一致しない場合があります。</summary>
    public IReadOnlyList<TRow> Rows { get; }

    /// <summary>非表示になった変更の件数など、表示に伴う注記です。</summary>
    public IReadOnlyList<string> Notes { get; }
}

/// <summary>表示する値の意味です。翻訳された文字列で状態を判定する必要はありません。</summary>
public enum StructureCellKind
{
    /// <summary>通常の値。</summary>
    Value,
    /// <summary>null の値。</summary>
    Null,
    /// <summary>空文字列。</summary>
    EmptyString,
    /// <summary>子のあるグループ。</summary>
    Group,
    /// <summary>空のグループ。</summary>
    EmptyGroup,
    /// <summary>片側に対応する値がない。</summary>
    Missing,
    /// <summary>対応はあるが、この側の値を表示しない。</summary>
    Hidden
}

/// <summary>表示用の文字列、表示ツリーの深さ、元の位置。対応する行がなければ深さと位置は null です。</summary>
public sealed class StructureCell
{
    private readonly E.StructurePath? source;
    private StructurePath? path;
    internal StructureCell(string text, StructureCellKind kind, int? depth, E.StructurePath? source)
        => (Text, Kind, Depth, this.source) = (text, kind, depth, source);

    /// <summary>状態の表示を含む文字列です。</summary>
    public string Text { get; }

    /// <summary>表示する値の種類です。</summary>
    public StructureCellKind Kind { get; }

    /// <summary>表示ツリーのルートを 0 とする深さです。</summary>
    public int? Depth { get; }

    /// <summary>表示を変更する前の元の位置です。</summary>
    public StructurePath? Path => source is null ? null : Volatile.Read(ref path)
        ?? LazyInitializer.EnsureInitialized(ref path, CreatePath);

    private StructurePath CreatePath() => new(source!);
}

/// <summary>単一入力の表示行です。Name は表示用の名前または経路、Group はグループ表の見出しです。</summary>
public sealed record StructureRow(string Name, string? Group, StructureCell Value);

/// <summary>比較の表示行です。行自体に変更がない場合、ChangeKind は null です。</summary>
public sealed record StructureComparisonRow(string Name, string? Group, StructureCell Before, StructureCell After,
    StructureChangeKind? ChangeKind, string Status);

public sealed partial class StructureResult
{
    /// <summary>この結果を自作画面用の行に変換します。文字列は HTML エンコードしていません。</summary>
    public StructureDisplay<StructureRow> Project(StructureStyle? style = null)
    {
        var output = new DisplayWriter();
        Write(output, style);
        return new(output.Values, output.Notes);
    }
}

public sealed partial class StructureComparison
{
    /// <summary>取得済みの比較を自作画面用の行に変換します。元の変更は保持します。</summary>
    public StructureDisplay<StructureComparisonRow> Project(StructureStyle? style = null)
    {
        var output = new DisplayWriter();
        Write(output, style);
        return new(output.Pairs, output.Notes);
    }
}

internal sealed class DisplayWriter : E.ReportWriter
{
    internal readonly List<StructureRow> Values = [];
    internal readonly List<StructureComparisonRow> Pairs = [];
    internal readonly List<string> Notes = [];
    private string? group;

    internal override string Escape(string text) => text;
    internal override string Indent(string name, int depth) => name;
    internal override string State(string label) => label;
    internal override void Header(params string[] labels) { }
    internal override void Heading(string text) => group = text;
    internal override void Note(string text) => Notes.Add(text);
    internal override void End() { }

    private static StructureCell Cell(string text, E.RenderCell value, E.ProjectedNode? node, int? depth) =>
        new(text, value.Kind switch
        {
            E.RenderCellKind.Value => StructureCellKind.Value,
            E.RenderCellKind.Null => StructureCellKind.Null,
            E.RenderCellKind.EmptyString => StructureCellKind.EmptyString,
            E.RenderCellKind.Group => StructureCellKind.Group,
            E.RenderCellKind.EmptyGroup => StructureCellKind.EmptyGroup,
            E.RenderCellKind.Missing => StructureCellKind.Missing,
            E.RenderCellKind.NotProjected => StructureCellKind.Hidden,
            _ => throw new InvalidOperationException()
        }, depth, node?.Origin.Path);

    internal override void Single(string name, string text, E.ProjectedNode node, int depth, E.RenderCell cell, bool tree)
        => Values.Add(new(name, group, Cell(text, cell, node, depth)));

    internal override void Pair(string name, string oldValue, string newValue, string status,
        E.ComparisonRow row, E.RenderCellPair pair, E.Change? direct)
        => Pairs.Add(new(name, group, Cell(oldValue, pair.Before, row.Before, row.BeforeDepth),
            Cell(newValue, pair.After, row.After, row.AfterDepth), direct switch
            {
                E.Change.Added => StructureChangeKind.Added,
                E.Change.Removed => StructureChangeKind.Removed,
                E.Change.Modified => StructureChangeKind.Modified,
                E.Change.Reordered => StructureChangeKind.Reordered,
                null => null,
                _ => throw new InvalidOperationException()
            }, status));

    internal override void Row(string name, params ReadOnlySpan<string> values) => throw new NotSupportedException();
    internal override void ListItem(int depth, string name, string value) => throw new NotSupportedException();
}
