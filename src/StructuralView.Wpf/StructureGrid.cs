using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Immutive.StructuralView.Wpf;

public sealed partial class StructureGrid : DataGrid, IDisposable
{
    private StructureGrid()
    {
        AutoGenerateColumns = CanUserAddRows = CanUserDeleteRows = CanUserReorderColumns = CanUserSortColumns = false;
        SelectionUnit = DataGridSelectionUnit.Cell;
        ClipboardCopyMode = DataGridClipboardCopyMode.None;
        HeadersVisibility = DataGridHeadersVisibility.Column;
        ColumnWidth = new DataGridLength(1, DataGridLengthUnitType.Star);
        DataObject.AddCopyingHandler(this, (_, e) =>
        {
            if (CurrentCell.IsValid && At(Items.IndexOf(CurrentItem), Columns.IndexOf(CurrentColumn))?.Access.CanCopy != true)
                e.CancelCommand();
        });
    }

    /// <summary>Detach this view from its session.</summary>
    public void Dispose()
    {
        DetachGrid();
        IsEnabled = false;
        ItemsSource = null;
    }

    private void InstallMenu()
    {
        var menu = new ContextMenu();
        MenuItem Add(string id, string label, string shortcut, Action action)
        {
            var item = new MenuItem { Name = id, Header = label, InputGestureText = shortcut };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }
        var copy = Add("Copy", ui.Copy, "Ctrl+C", () => Transfer(true));
        var pasteItem = Add("Paste", ui.Paste, "Ctrl+V", () => Transfer(false));
        menu.Items.Add(new Separator());
        Add("SelectAll", ui.SelectAll, "Ctrl+A", SelectAllCells);
        menu.Opened += (_, _) =>
        {
            copy.IsEnabled = CopySelection() != null;
            pasteItem.IsEnabled = CanPasteHere();
        };
        ContextMenu = menu;
    }

    /// <inheritdoc/>
    protected override void OnPreviewMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseRightButtonDown(e);
        if (e.Handled || editing >= 0) return;
        for (var node = e.OriginalSource as Visual; node != null && node != this;
             node = VisualTreeHelper.GetParent(node) as Visual)
        {
            if (node is not DataGridCell cell) continue;
            if (!cell.IsSelected)
            {
                SelectedCells.Clear();
                CurrentCell = new DataGridCellInfo(cell);
                cell.IsSelected = true;
                cell.Focus();
            }
            break;
        }
    }

    private Window? detailWindow;
    private (int, int) Position() => CurrentCell.IsValid ? (Items.IndexOf(CurrentItem), Columns.IndexOf(CurrentColumn)) : (-1, -1);
    private void ShowDetail(string title, StructureEditor control)
    {
        var window = new Window { Title = title, Width = 580, Height = 330, ShowInTaskbar = false, Content = control };
        if (Window.GetWindow(this) is { } owner) window.Owner = owner;
        detailWindow = window;
        window.Closed += (_, _) => { detailWindow = null; ClosedDetail(); };
        window.Show();
    }
    private void UpdateTitle(string title)
    {
        if (detailWindow != null) detailWindow.Title = title;
    }
    private void CloseDetail() => detailWindow?.Close();
    private void ReturnFocus(int row, int col)
    {
        CurrentCell = new DataGridCellInfo(Items[row], Columns[col]);
        ScrollIntoView(Items[row], Columns[col]);
        UpdateLayout();
        if (Columns[col].GetCellContent(Items[row])?.Parent is DataGridCell cell) cell.Focus();
        else Focus();
    }

    /// <inheritdoc/>
    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        if (e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(this, source) is DataGridRow row &&
            row.Item == CurrentItem && SelectedCells.Count == 1)
            OpenCurrentGroup();
    }

    private sealed class Value : INotifyPropertyChanged
    {
        public string? Heading { get; set; }
        public string Text { get; set; } = "";
        public string Hint { get; private set; } = "";
        public Brush Background { get; private set; } = Brushes.Transparent;
        public bool Enabled { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;

        internal void Update(StructureEditor.Entry? item)
        {
            Text = item?.Text ?? "";
            Hint = item?.Detail ?? "";
            Background = item?.Error != null ? Brushes.MistyRose :
                item?.Original != null ? Brushes.LemonChiffon : Brushes.Transparent;
            Enabled = item?.Access.Focusable == true;
            PropertyChanged?.Invoke(this, new(null));
        }
    }

    private Value[][] values = [];

    private void AfterEdit(Action action) => Dispatcher.BeginInvoke(action);

    private void DisplayRows(StructureEditor.Entry[] fields, bool rebuild, List<string?> headings)
    {
        if (rebuild)
        {
            CancelEdit();
            SelectedCells.Clear();
            ItemsSource = null;
            Columns.Clear();
            for (int j = 0; j < fields.Length; j++)
            {
                var style = new Style(typeof(DataGridCell));
                style.Setters.Add(new Setter(BackgroundProperty, new Binding($"[{j}].Background")));
                style.Setters.Add(new Setter(ToolTipProperty, new Binding($"[{j}].Hint")));
                style.Setters.Add(new Setter(IsEnabledProperty, new Binding($"[{j}].Enabled")));
                style.Triggers.Add(new Trigger
                {
                    Property = DataGridCell.IsSelectedProperty, Value = true,
                    Setters = { new Setter(BackgroundProperty, SystemColors.HighlightBrush),
                        new Setter(ForegroundProperty, SystemColors.HighlightTextBrush) }
                });
                Columns.Add(new DataGridTextColumn
                {
                    Header = fields[j].Label, DisplayIndex = j, CellStyle = style, IsReadOnly = fields[j].Children != null,
                    Binding = new Binding($"[{j}].Text") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.Explicit }
                });
            }
            // Initialize the display map before a refresh can clear unrealized columns.
            // 初回描画前に列を再構築する場合も、先に表示順を確定しておく。
            if (Columns.Count != 0) _ = ColumnFromDisplayIndex(0);
            values = data.Select(row => row.Select(_ => new Value()).ToArray()).ToArray();
            ItemsSource = values;
        }
        if (headings.Any(h => !string.IsNullOrEmpty(h)))
        {
            if (RowStyle == null)
            {
                var headerStyle = new Style(typeof(DataGridRow));
                headerStyle.Setters.Add(new Setter(DataGridRow.HeaderProperty, new Binding("[0].Heading")));
                RowStyle = headerStyle;
            }
            HeadersVisibility = DataGridHeadersVisibility.All;
        }
        else if (HeadersVisibility == DataGridHeadersVisibility.All && RowStyle != null)
            HeadersVisibility = DataGridHeadersVisibility.Column;
        for (int i = 0; i < data.Length; i++)
        {
            values[i][0].Heading = headings[i];
            for (int j = 0; j < fields.Length; j++) values[i][j].Update(data[i][j]);
        }
    }

    /// <inheritdoc/>
    protected override void OnBeginningEdit(DataGridBeginningEditEventArgs e)
    {
        base.OnBeginningEdit(e);
        if (!e.Cancel) e.Cancel = !Start(Items.IndexOf(e.Row.Item), Columns.IndexOf(e.Column));
    }

    /// <inheritdoc/>
    protected override void OnCellEditEnding(DataGridCellEditEndingEventArgs e)
    {
        base.OnCellEditEnding(e);
        if (e.Cancel) return;
        if (e.EditAction == DataGridEditAction.Commit && e.EditingElement is TextBox box)
            Finish(Items.IndexOf(e.Row.Item), Columns.IndexOf(e.Column), box.Text);
        else editing = -1;
    }

    /// <inheritdoc/>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (editing < 0 && e.Key == Key.Enter && OpenCurrentGroup() != null)
        {
            e.Handled = true;
            return;
        }
        if (editing < 0 && ((Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.C or Key.V or Key.Insert) ||
            (Keyboard.Modifiers == ModifierKeys.Shift && e.Key == Key.Insert)))
        {
            e.Handled = true;
            Transfer(e.Key == Key.C || (e.Key == Key.Insert && Keyboard.Modifiers == ModifierKeys.Control));
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    private IEnumerable<(int Row, int Col)> Selection() =>
        SelectedCells.Select(c => (Items.IndexOf(c.Item), Columns.IndexOf(c.Column)));

    private static string? ReadClipboard() => Clipboard.ContainsText() ? Clipboard.GetText() : null;
    private static void WriteClipboard(string text) => Clipboard.SetText(text);
}
