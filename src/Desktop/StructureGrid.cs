using System.Globalization;
using Immutive.StructuralView.Editing;

#if WINFORMS
namespace Immutive.StructuralView.WinForms;
#else
namespace Immutive.StructuralView.Wpf;
#endif

/// <summary>Native cell selection over a flat, keyed collection. All operations run on the UI thread.</summary>
public sealed partial class StructureGrid
{
    private StructureEditor.Entry?[][] data = [];
    private Action? detach;
    private Func<EditRange, string, PasteResult>? paste;
    private bool refreshing;
    private long revision;
    private long editing = -1;

    public static StructureGrid Create<T, F, V>(EditSession<T, F> session, StructureRepeat<T, V> repeat,
        Func<EditMember, EditAccess>? access = null, CultureInfo? culture = null)
        where T : class where F : IEditFields
    {
        ArgumentNullException.ThrowIfNull(session);
        var id = session.RepeatId(repeat);
        culture ??= CultureInfo.CurrentCulture;
        var grid = new StructureGrid();
        void Update(object? sender, EventArgs args)
        {
            var visitor = new StructureEditor.Visitor(access, culture, session.IsSaving, session.Problems, id);
            session.Fields.Visit(visitor);
            grid.Render(visitor.Rows);
        }
        Update(null, EventArgs.Empty);
        session.Changed += Update;
        grid.detach = () => session.Changed -= Update;
        grid.paste = (range, text) => session.Paste(range, text, e => e is ArgumentException);
        return grid;
    }

    private void DetachGrid()
    {
        detach?.Invoke();
        detach = null;
        paste = null;
        data = [];
        revision++;
    }

    private void Render(List<StructureEditor.Entry[]> rows)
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
            DisplayRows(fields, rebuild);
        }
        finally { refreshing = false; }
    }

    private StructureEditor.Entry? At(int row, int col) =>
        (uint)row < (uint)data.Length && (uint)col < (uint)data[row].Length ? data[row][col] : null;

    private bool Start(int row, int col)
    {
        if (refreshing || At(row, col)?.Cell?.Access.CanEdit != true) return false;
        editing = revision;
        return true;
    }

    private void Finish(int row, int col, string text)
    {
        long start = editing;
        editing = -1;
        if (!refreshing && revision == start && At(row, col)?.Cell is { } cell && cell.Text != text)
            cell.Input(text);
    }

    private EditRange? Rectangle()
    {
        if (paste == null || refreshing || editing >= 0) return null;
        var selected = Selection().ToHashSet();
        if (selected.Count == 0) return null;
        int top = selected.Min(p => p.Row), bottom = selected.Max(p => p.Row);
        int left = selected.Min(p => p.Col), right = selected.Max(p => p.Col);
        if ((long)(bottom - top + 1) * (right - left + 1) != selected.Count) return null;
        var rows = new List<EditCell[]>();
        for (int i = top; i <= bottom; i++)
        {
            var cells = new List<EditCell>();
            for (int j = left; j <= right; j++)
            {
                if (At(i, j)?.Cell is not { } cell) return null;
                cells.Add(cell);
            }
            rows.Add(cells.ToArray());
        }
        return new(rows);
    }

    public string? CopySelection() => Rectangle()?.Copy();

    public PasteResult PasteSelection(string text) =>
        Rectangle() is { } range && paste != null ? paste(range, text) : PasteResult.Shape;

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
            return text != null && before == revision && paste != null &&
                paste(range, text) == PasteResult.Applied;
        }
        catch (System.Runtime.InteropServices.ExternalException) { return false; } // Clipboard temporarily busy.
    }
}
