using System.Drawing;
using System.Windows.Forms;

namespace Immutive.StructuralView.WinForms;

public sealed partial class StructureGrid : DataGridView
{
    private StructureGrid()
    {
        AllowUserToAddRows = AllowUserToDeleteRows = AllowUserToOrderColumns = false;
        ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
        SelectionMode = DataGridViewSelectionMode.CellSelect;
        RowHeadersVisible = false;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DetachGrid();
        base.Dispose(disposing);
    }

    private void DisplayRows(StructureEditor.Entry[] fields, bool rebuild)
    {
        if (rebuild)
        {
            CancelEdit();
            Rows.Clear();
            Columns.Clear();
            foreach (var field in fields)
                Columns.Add(new DataGridViewTextBoxColumn { HeaderText = field.Label, SortMode = DataGridViewColumnSortMode.NotSortable });
            if (data.Length > 0) Rows.Add(data.Length);
            ClearSelection();
        }
        for (int i = 0; i < data.Length; i++)
            for (int j = 0; j < fields.Length; j++)
            {
                var cell = Rows[i].Cells[j];
                var entry = data[i][j];
                cell.ReadOnly = entry?.Access.CanEdit != true;
                cell.Value = entry?.Text;
                cell.ToolTipText = entry?.Detail ?? "";
                cell.ErrorText = entry?.Error ?? "";
                cell.Style.BackColor = entry?.Error != null ? Color.MistyRose :
                    entry?.Original != null ? Color.LemonChiffon : SystemColors.Window;
                cell.Style.ForeColor = entry?.Access.Focusable == true ? SystemColors.WindowText : SystemColors.GrayText;
            }
    }

    protected override void OnCellBeginEdit(DataGridViewCellCancelEventArgs e)
    {
        base.OnCellBeginEdit(e);
        if (!e.Cancel) e.Cancel = !Start(e.RowIndex, e.ColumnIndex);
    }

    protected override void OnCellEndEdit(DataGridViewCellEventArgs e)
    {
        base.OnCellEndEdit(e);
        if (refreshing || At(e.RowIndex, e.ColumnIndex) == null) { editing = -1; return; }
        var cell = Rows[e.RowIndex].Cells[e.ColumnIndex];
        Finish(e.RowIndex, e.ColumnIndex, cell.Value?.ToString() ?? "");
        if (At(e.RowIndex, e.ColumnIndex) is { } entry) cell.Value = entry.Text;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!IsCurrentCellInEditMode && keyData is (Keys.Control | Keys.C) or (Keys.Control | Keys.V)
            or (Keys.Control | Keys.Insert) or (Keys.Shift | Keys.Insert))
        {
            Transfer(keyData is (Keys.Control | Keys.C) or (Keys.Control | Keys.Insert));
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnEditingControlShowing(DataGridViewEditingControlShowingEventArgs e)
    {
        base.OnEditingControlShowing(e);
        if (e.Control is TextBox text)
            text.ShortcutsEnabled = CurrentCell is { } c && At(c.RowIndex, c.ColumnIndex)?.Access.CanCopy == true;
    }

    private IEnumerable<(int Row, int Col)> Selection() =>
        SelectedCells.Cast<DataGridViewCell>().Select(c => (c.RowIndex, c.ColumnIndex));

    private static string? ReadClipboard() => Clipboard.ContainsText() ? Clipboard.GetText() : null;
    private static void WriteClipboard(string text) => Clipboard.SetText(text);
}
