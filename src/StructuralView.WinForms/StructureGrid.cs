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

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DetachGrid();
            defaultMenu?.Dispose();
            defaultMenu = null;
        }
        base.Dispose(disposing);
    }

    private ContextMenuStrip? defaultMenu;

    private void InstallMenu()
    {
        var menu = defaultMenu = new ContextMenuStrip();
        ToolStripMenuItem Add(string id, string label, string shortcut, Action action)
        {
            var item = new ToolStripMenuItem(label, null, (_, _) => action())
                { Name = id, ShortcutKeyDisplayString = shortcut };
            menu.Items.Add(item);
            return item;
        }
        var copy = Add("Copy", ui.Copy, "Ctrl+C", () => Transfer(true));
        var pasteItem = Add("Paste", ui.Paste, "Ctrl+V", () => Transfer(false));
        menu.Items.Add(new ToolStripSeparator());
        Add("SelectAll", ui.SelectAll, "Ctrl+A", SelectAll);
        menu.Opening += (_, _) =>
        {
            copy.Enabled = CopySelection() != null;
            pasteItem.Enabled = CanPasteHere();
        };
        ContextMenuStrip = menu;
    }

    /// <inheritdoc/>
    protected override void OnCellMouseDown(DataGridViewCellMouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.ColumnIndex >= 0 && !IsCurrentCellInEditMode)
        {
            var cell = Rows[e.RowIndex].Cells[e.ColumnIndex];
            if (!cell.Selected)
            {
                ClearSelection();
                CurrentCell = cell;
                cell.Selected = true;
            }
        }
        base.OnCellMouseDown(e);
    }

    private Form? detailWindow;
    private (int, int) Position() => CurrentCell is { } cell ? (cell.RowIndex, cell.ColumnIndex) : (-1, -1);
    private void ShowDetail(string title, StructureEditor control)
    {
        var window = new Form { Text = title, Width = 580, Height = 330, ShowInTaskbar = false };
        detailWindow = window;
        control.Dock = DockStyle.Fill;
        window.Controls.Add(control);
        window.FormClosed += (_, _) => { detailWindow = null; ClosedDetail(); };
        if (FindForm() is { } owner) window.Show(owner);
        else window.Show();
    }
    private void UpdateTitle(string title)
    {
        if (detailWindow != null) detailWindow.Text = title;
    }
    private void CloseDetail() => detailWindow?.Close();
    private void ReturnFocus(int row, int col)
    {
        CurrentCell = Rows[row].Cells[col];
        Focus();
    }

    /// <inheritdoc/>
    protected override void OnCellClick(DataGridViewCellEventArgs e)
    {
        base.OnCellClick(e);
        if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && Position() == (e.RowIndex, e.ColumnIndex))
            OpenCurrentGroup();
    }

    private void AfterEdit(Action action) => BeginInvoke(action);

    private void DisplayRows(StructureEditor.Entry[] fields, bool rebuild, List<string?> headings)
    {
        if (rebuild)
        {
            CancelEdit();
            Rows.Clear();
            Columns.Clear();
            foreach (var field in fields)
                Columns.Add(field.Children != null
                    ? new DataGridViewButtonColumn { HeaderText = field.Label }
                    : new DataGridViewTextBoxColumn { HeaderText = field.Label, SortMode = DataGridViewColumnSortMode.NotSortable });
            if (data.Length > 0) Rows.Add(data.Length);
            ClearSelection();
        }
        RowHeadersVisible = headings.Any(h => !string.IsNullOrEmpty(h));
        if (RowHeadersVisible)
        {
            RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.AutoSizeToDisplayedHeaders;
            for (int i = 0; i < headings.Count; i++) Rows[i].HeaderCell.Value = headings[i];
        }
        for (int i = 0; i < data.Length; i++)
            for (int j = 0; j < fields.Length; j++)
            {
                var cell = Rows[i].Cells[j];
                var entry = data[i][j];
                cell.ReadOnly = entry?.Cell == null || !entry.Access.CanEdit;
                cell.Value = entry?.Text;
                cell.ToolTipText = entry?.Detail ?? "";
                cell.ErrorText = entry?.Error ?? "";
                cell.Style.BackColor = entry?.Error != null ? Color.MistyRose :
                    entry?.Original != null ? Color.LemonChiffon : SystemColors.Window;
                cell.Style.ForeColor = entry?.Access.Focusable == true ? SystemColors.WindowText : SystemColors.GrayText;
            }
    }

    /// <inheritdoc/>
    protected override void OnCellBeginEdit(DataGridViewCellCancelEventArgs e)
    {
        base.OnCellBeginEdit(e);
        if (!e.Cancel) e.Cancel = !Start(e.RowIndex, e.ColumnIndex);
    }

    /// <inheritdoc/>
    protected override void OnCellEndEdit(DataGridViewCellEventArgs e)
    {
        base.OnCellEndEdit(e);
        if (refreshing || At(e.RowIndex, e.ColumnIndex) == null) { editing = -1; return; }
        var cell = Rows[e.RowIndex].Cells[e.ColumnIndex];
        Finish(e.RowIndex, e.ColumnIndex, cell.Value?.ToString() ?? "");
        if (At(e.RowIndex, e.ColumnIndex) is { } entry) cell.Value = entry.Text;
    }

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!IsCurrentCellInEditMode && keyData == Keys.Enter && OpenCurrentGroup() != null) return true;
        if (!IsCurrentCellInEditMode && keyData is (Keys.Control | Keys.C) or (Keys.Control | Keys.V)
            or (Keys.Control | Keys.Insert) or (Keys.Shift | Keys.Insert))
        {
            Transfer(keyData is (Keys.Control | Keys.C) or (Keys.Control | Keys.Insert));
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <inheritdoc/>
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
