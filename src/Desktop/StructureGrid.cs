using System.Globalization;
using Immutive.StructuralView.Inputs;
using Immutive.StructuralView.Editing;

#if WINFORMS
namespace Immutive.StructuralView.WinForms;
#else
namespace Immutive.StructuralView.Wpf;
#endif

/// <summary>Native cell selection over a keyed collection. All operations run on the UI thread.</summary>
public sealed partial class StructureGrid
{
    private StructureEditor.Entry?[][] data = [];
    private Action? detach;
    private Func<EditRange, string, PasteResult>? paste;
    private bool refreshing, committing, queued;
    private long revision;
    private long editing = -1;

    /// <summary>Create a view with independent value formatting, UI language and EditorLabels.* overrides.</summary>
    public static StructureGrid Create<T, F, V>(EditSession<T, F> session, StructureRepeat<T, V> repeat,
        Func<EditMember, EditAccess>? access = null, CultureInfo? culture = null,
        StructureLabels? labels = null, CultureInfo? language = null)
        where T : class where F : IEditFields => CreateWithGroups(session, repeat, [], access, culture, labels, language);

    /// <summary>Create a grid with grouped columns and optional UI translations.</summary>
    public static StructureGrid CreateWithGroups<T, F, V>(EditSession<T, F> session, StructureRepeat<T, V> repeat,
        IReadOnlyList<EditGroupColumn<T>> columns, Func<EditMember, EditAccess>? access = null, CultureInfo? culture = null,
        StructureLabels? labels = null, CultureInfo? language = null)
        where T : class where F : IEditFields => CreateView(session, repeat, columns, null, access, culture, labels, language);

    /// <summary>Create a grid from the selected rows and optional UI translations.</summary>
    public static StructureGrid CreateView<T, F, V>(EditSession<T, F> session, StructureRepeat<T, V> repeat,
        IReadOnlyList<EditGroupColumn<T>> columns, EditRowView? view,
        Func<EditMember, EditAccess>? access = null, CultureInfo? culture = null,
        StructureLabels? labels = null, CultureInfo? language = null)
        where T : class where F : IEditFields
    {
        ArgumentNullException.ThrowIfNull(session);
        var id = session.RepeatId(repeat);
        culture ??= CultureInfo.CurrentCulture;
        var grid = new StructureGrid { ui = new(language ?? culture, labels) };
        var formats = columns.Count == 0 ? null : columns.ToDictionary(c => c.Id,
            c => new Func<Func<string, EditCell?>, string>(c.Format));
        void Update(object? sender, EventArgs args)
        {
            // Native controls cannot rebuild their rows inside an edit-ending event.
            // 編集終了イベント中は同じ表の行を作り直せないため、次の UI 処理で再評価する。
            if (view != null && grid.committing)
            {
                grid.revision++;
                if (!grid.queued)
                {
                    grid.queued = true;
                    grid.AfterEdit(() =>
                    {
                        grid.queued = false;
                        if (grid.detach != null) Update(null, EventArgs.Empty);
                    });
                }
                return;
            }
            var visitor = new StructureEditor.Visitor(access, culture, grid.ui, session.IsSaving, session.Problems, id, formats, view);
            session.Fields.Visit(visitor);
            grid.Render(visitor.Rows, visitor.Headings);
        }
        Update(null, EventArgs.Empty);
        session.Changed += Update;
        grid.detach = () => session.Changed -= Update;
        grid.paste = (range, text) => session.Paste(range, text, e => e is ArgumentException);
        grid.InstallMenu();
        return grid;
    }

    private readonly Immutive.StructuralView.Inputs.DetailBaseline baseline = new();
    private EditorText ui;
    private string Title(StructureEditor.Entry group)
    {
        int count = baseline.Count(group.Address, group.Children!.Select(e => (e.Address, e.DetailState)));
        return group.Label + " · " + ui.ChangedSinceOpen + " " + count;
    }

    private string? opened;
    private StructureEditor? editor;

    /// <summary>Select the target in the current view and open its detail if necessary.</summary>
    public bool TryReveal(EditProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        if (detach == null || refreshing || committing || queued) return false;
        for (int r = 0; r < data.Length; r++)
        for (int c = 0; c < data[r].Length; c++)
        {
            if (data[r][c] is not { Access.Focusable: true } entry) continue;
            if (entry.Matches(problem))
            {
                ReturnFocus(r, c);
                return true;
            }
            if (entry.Children?.Any(child => child.Matches(problem)) != true) continue;
            ReturnFocus(r, c);
            return OpenCurrentGroup()?.TryReveal(problem) == true;
        }
        return false;
    }

    /// <summary>Open the current group cell. The grid owns the returned editor.</summary>
    public StructureEditor? OpenCurrentGroup()
    {
        var (row, col) = Position();
        if (refreshing || queued || At(row, col) is not { Children: { } children, Access.Focusable: true } item) return null;
        if (opened == item.Address) return editor;
        // When switching rows the new selection already owns focus.
        // 別の行を開く場合は、前の詳細を閉じても選択を戻さない。
        opened = null;
        CloseDetail();
        opened = item.Address;
        editor = StructureEditor.Detail();
        editor.Render(children);
        ShowDetail(Title(item), editor);
        return editor;
    }

    private void ClosedDetail()
    {
        baseline.Clear();
        editor?.Dispose();
        editor = null;
        var address = opened;
        opened = null;
        if (address == null || refreshing || detach == null) return;
        for (int r = 0; r < data.Length; r++)
            for (int c = 0; c < data[r].Length; c++)
                if (data[r][c]?.Address == address) { ReturnFocus(r, c); return; }
    }

    private void DetachGrid()
    {
        detach?.Invoke();
        detach = null;
        CloseDetail();
        paste = null;
        data = [];
        revision++;
    }

    private void Render(List<StructureEditor.Entry[]> rows, List<string?> headings)
    {
        // A hidden cell must never shift its neighbour into the wrong column.
        // 非表示のセルがあっても、隣の項目を別の列に移動させない。
        var fields = rows.SelectMany(r => r).DistinctBy(e => e.Id).ToArray();
        var next = rows.Select(r => fields.Select(f => r.FirstOrDefault(e => e.Id == f.Id)).ToArray()).ToArray();
        bool rebuild = next.Length != data.Length || next.Where((r, i) =>
            !r.Select(e => e?.Address).SequenceEqual(data[i].Select(e => e?.Address))).Any();
        refreshing = true;
        revision++;
        try
        {
            data = next;
            DisplayRows(fields, rebuild, headings);
            if (opened != null)
            {
                var group = rows.SelectMany(r => r).FirstOrDefault(i => i.Address == opened);
                if (group is { Access.Focusable: true, Children: { } children })
                {
                    editor!.Render(children);
                    UpdateTitle(Title(group));
                }
                else CloseDetail();
            }
        }
        finally { refreshing = false; }
    }

    private StructureEditor.Entry? At(int row, int col) =>
        (uint)row < (uint)data.Length && (uint)col < (uint)data[row].Length ? data[row][col] : null;

    private bool Start(int row, int col)
    {
        if (refreshing || queued || At(row, col)?.Cell?.Access.CanEdit != true) return false;
        editing = revision;
        return true;
    }

    private void Finish(int row, int col, string text)
    {
        long start = editing;
        editing = -1;
        if (!refreshing && revision == start && At(row, col)?.Cell is { } cell && cell.Text != text)
        {
            committing = true;
            try { cell.Input(text); }
            finally { committing = false; }
        }
    }

    private (int Top, int Left, int Bottom, int Right)? Rectangle()
    {
        if (paste == null || refreshing || queued || editing >= 0) return null;
        var selected = Selection().ToHashSet();
        if (selected.Count == 0) return null;
        int top = selected.Min(p => p.Row), bottom = selected.Max(p => p.Row);
        int left = selected.Min(p => p.Col), right = selected.Max(p => p.Col);
        if ((long)(bottom - top + 1) * (right - left + 1) != selected.Count) return null;
        return (top, left, bottom, right);
    }

    /// <summary>Copy the selected rectangle if all its cells permit copying.</summary>
    public string? CopySelection()
    {
        if (Rectangle() is not { } rect) return null;
        var output = new System.Text.StringBuilder();
        try
        {
            for (int i = rect.Top; i <= rect.Bottom; i++)
            {
                if (i != rect.Top) output.Append("\r\n");
                for (int j = rect.Left; j <= rect.Right; j++)
                {
                    if (At(i, j) is not { } entry || !(entry.Cell?.Access ?? entry.DisplayAccess?.Invoke() ?? default).CanCopy)
                        return null;
                    if (j != rect.Left) output.Append('\t');
                    output.Append(ClipboardText.Encode(entry.Cell?.Text ?? entry.Text,
                        entry.TextValue || entry.Cell?.IsInvalid == true));
                }
            }
            return output.ToString();
        }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>Apply text to the selection as a single draft operation.</summary>
    public PasteResult PasteSelection(string text) =>
        Rectangle() is { } rect ? PasteAt(rect.Top, rect.Left, text) : PasteResult.Shape;

    private PasteResult PasteAt(int top, int left, string text)
    {
        if (paste == null || At(top, left) == null) return PasteResult.Shape;
        // Use the source footprint once. Never tile a large selection or clip a protected column.
        // 選択範囲の左上から元の大きさで一度だけ貼り付ける。繰り返しや切り捨ては行わない。
        var inputs = ClipboardText.Decode(text, data.Length - top, data[top].Length - left);
        if (inputs == null || inputs.Any(row => row.Count != inputs[0].Count)) return PasteResult.Shape;
        var rows = new List<EditCell[]>();
        for (int i = 0; i < inputs.Count; i++)
        {
            var cells = new EditCell[inputs[i].Count];
            for (int j = 0; j < cells.Length; j++)
            {
                if (At(top + i, left + j)?.Cell is not { } cell) return PasteResult.Denied;
                cells[j] = cell;
            }
            rows.Add(cells);
        }
        return paste(new EditRange(rows), text);
    }

    private bool CanPasteHere() => Rectangle() is { } r && At(r.Top, r.Left)?.Cell?.Access.CanEdit == true;

    private void Transfer(bool copy)
    {
        if (!TryTransfer(copy)) System.Media.SystemSounds.Beep.Play();
    }

    private bool TryTransfer(bool copy)
    {
        try
        {
            if (copy)
            {
                if (CopySelection() is not { } value) return false;
                WriteClipboard(value);
                return true;
            }
            // Reading the system clipboard may pump messages. Freeze the selection before the read.
            long before = revision;
            if (Rectangle() is not { } range) return false;
            var text = ReadClipboard();
            return text != null && before == revision && Rectangle() == range &&
                PasteAt(range.Top, range.Left, text) == PasteResult.Applied;
        }
        catch (System.Runtime.InteropServices.ExternalException) { return false; } // Clipboard temporarily busy.
    }
}
