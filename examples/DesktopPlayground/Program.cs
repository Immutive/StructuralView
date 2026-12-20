using System.Globalization;
using System.Windows.Automation;
using System.Windows.Forms.Integration;
using EditingDomain;
using Immutive.StructuralView.Editing;
using FormsEditor = Immutive.StructuralView.WinForms.StructureEditor;
using WpfEditor = Immutive.StructuralView.Wpf.StructureEditor;
using FormsGrid = Immutive.StructuralView.WinForms.StructureGrid;
using WpfGrid = Immutive.StructuralView.Wpf.StructureGrid;
using W = System.Windows.Controls;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        var shipment = new Shipment(new(10, 20), [new(7, 5m, 2), new(8, 6m, 1)], 1m, "Box");
        var session = Shipment.StructureSchema.BeginEdit(shipment);
        var price = session.FieldId(Shipment.StructureFields.Parcels.All().Price);
        var mode = EditMode.Editable;
        bool allowCopy = true;
        EditAccess Policy(EditMember member) => new(member.Id == price ? mode : EditMode.Editable, member.Id != price || allowCopy);
        session.ValidateWith(f => f.Fee.Value < 0 ? [
            f.Fee.Problem("Review fee", warning: true), f.Fee.Problem("Negative fee"), f.Fee.Problem("Fee too small")
        ] : []);

        // Both native controls observe one session on the same UI thread.
        // 同じ UI スレッドで二つの画面が一つのセッションを購読する。
        using var forms = FormsEditor.Create(session, Policy, CultureInfo.InvariantCulture);
        using var wpf = WpfEditor.Create(session, Policy, CultureInfo.InvariantCulture);
        // A typed repeat selects the same keyed table in both views.
        // 型付きの繰り返し指定で、両方の表を同じ行に結び付ける。
        var parcels = Shipment.StructureFields.Parcels.Source;
        using var leftGrid = FormsGrid.Create(session, parcels, Policy, CultureInfo.InvariantCulture);
        using var rightGrid = WpfGrid.Create(session, parcels, Policy, CultureInfo.InvariantCulture);
        // Extend the native menus without replacing the built-in clipboard commands.
        // 標準のコピー・貼り付けを残し、アプリ固有の操作を末尾に追加する。
        var formsMenu = leftGrid.ContextMenuStrip!;
        var wpfMenu = rightGrid.ContextMenu!;
        formsMenu.Items.Add(new ToolStripSeparator());
        formsMenu.Items.Add("Reset shipment", null, (_, _) => session.Revert());
        wpfMenu.Items.Add(new W.Separator());
        var resetItem = new W.MenuItem { Header = "Reset shipment" };
        resetItem.Click += (_, _) => session.Revert();
        wpfMenu.Items.Add(resetItem);
        // The summary receives formatted values only for permitted fields of this row.
        // 要約には、同じ行で表示・コピーを許可した子項目の値だけを渡す。
        var orders = Deliveries.StructureFields.Orders;
        var address = orders.All().ShipTo;
        var deliveries = Deliveries.StructureSchema.BeginEdit(new Deliveries(
            [new(7, 1, new("Tokyo", "HQ", 2), 10m), new(8, 2, new("Osaka", "West", 3), 20m)]));
        var column = deliveries.GroupColumn(address.Source,
            text => text(address.City) + (text(address.Site) is { } site ? " · " + site : ""));
        var siteId = deliveries.FieldId(address.Site);
        var addressMode = EditMode.Editable;
        bool redact = false;
        EditAccess AddressPolicy(EditMember m) =>
            new(m.Id == column.Id ? addressMode : EditMode.Editable, !redact || m.Id != siteId);
        // The left grid and the total use the same query. The right grid keeps storage order.
        // 左の表と合計は同じ抽出条件を使い、右の表は保存順を維持する。
        bool filterOrders = false;
        var orderView = deliveries.RowView(f => f.Orders,
            orderBy: r => filterOrders ? r.Price.Value : 0m, descending: true,
            filter: r => !filterOrders || r.Price.Value >= 10m,
            group: r => filterOrders ? (r.Quantity.Value == 1 ? "Single" : "Multiple") : null);
        using var leftOrders = FormsGrid.CreateView(deliveries, orders.Source, [column], orderView, AddressPolicy, CultureInfo.InvariantCulture);
        using var rightOrders = WpfGrid.CreateWithGroups(deliveries, orders.Source, [column], AddressPolicy, CultureInfo.InvariantCulture);
        if (args.Contains("--check"))
        {
            Check();
            return;
        }

        using var window = new Form { Text = "Shipment — WinForms / WPF", Width = 1140, Height = 740 };
        var split = new SplitContainer { Dock = DockStyle.Fill, Width = 1100, SplitterDistance = 550 };
        forms.Dock = DockStyle.Fill;
        split.Panel1.Controls.Add(forms);
        split.Panel2.Controls.Add(new ElementHost { Dock = DockStyle.Fill, Child = wpf });
        leftGrid.Dock = DockStyle.Bottom;
        leftGrid.Height = 185;
        split.Panel1.Controls.Add(leftGrid);
        split.Panel2.Controls.Add(new ElementHost { Dock = DockStyle.Bottom, Height = 185, Child = rightGrid });
        leftOrders.Dock = DockStyle.Bottom;
        leftOrders.Height = 140;
        split.Panel1.Controls.Add(leftOrders);
        split.Panel2.Controls.Add(new ElementHost { Dock = DockStyle.Bottom, Height = 140, Child = rightOrders });
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        var update = new Button { Text = "Set price to 12", AutoSize = true };
        update.Click += (_, _) => session.Fields.Parcels.ByKey(7).Price.Set(12m);
        var reset = new Button { Text = "Reset shipment", AutoSize = true };
        reset.Click += (_, _) => session.Revert();
        var save = new Button { Text = "Save shipment in memory", AutoSize = true };
        var status = new System.Windows.Forms.Label { AutoSize = true };
        save.Click += async (_, _) =>
        {
            try
            {
                var accepted = await session.CommitAsync((value, _) => Task.FromResult<Shipment?>(value));
                status.Text = accepted ? "Saved" : "No changes or invalid input";
            }
            catch (ArgumentException) { status.Text = "Check the delivery interval"; }
        };
        var readOnly = new CheckBox { Text = "Read-only address", AutoSize = true };
        readOnly.CheckedChanged += (_, _) =>
        {
            addressMode = readOnly.Checked ? EditMode.ReadOnly : EditMode.Editable;
            deliveries.Refresh();
        };
        var filtered = new CheckBox { Text = "Left: price ≥ 10, grouped", AutoSize = true };
        filtered.CheckedChanged += (_, _) => { filterOrders = filtered.Checked; deliveries.Refresh(); };
        var total = new System.Windows.Forms.Label { AutoSize = true };
        void RefreshTotal() => total.Text = $"Total: {orderView.Rows().Sum(r => r.Fields.Price.Value * r.Fields.Quantity.Value)}";
        deliveries.Changed += (_, _) => RefreshTotal();
        RefreshTotal();
        var saveOrders = new Button { Text = "Save orders in memory", AutoSize = true };
        saveOrders.Click += async (_, _) =>
        {
            var accepted = await deliveries.CommitAsync((value, _) => Task.FromResult<Deliveries?>(value));
            status.Text = accepted ? "Orders saved" : "No changes or invalid input";
        };
        var find = new Button { Text = "Go to first issue", AutoSize = true };
        find.Click += (_, _) =>
        {
            foreach (var problem in session.Problems)
                if (leftGrid.TryReveal(problem) || forms.TryReveal(problem)) return;
            foreach (var problem in deliveries.Problems)
                if (leftOrders.TryReveal(problem) || rightOrders.TryReveal(problem)) return;
            status.Text = "No visible validation issues";
        };
        actions.Controls.AddRange(new Control[] { update, reset, save, find, status, readOnly, saveOrders, filtered, total });
        window.Controls.Add(split);
        window.Controls.Add(actions);
        Application.Run(window);

        void Check()
        {
            var panel = (FlowLayoutPanel)forms.Controls[0];
            var stack = (W.StackPanel)((W.ScrollViewer)wpf.Content).Content;
            IEnumerable<TextBox> Left(string name) => panel.Controls.OfType<FlowLayoutPanel>()
                .SelectMany(p => p.Controls.OfType<TextBox>()).Where(b => b.AccessibleName == name);
            IEnumerable<W.TextBox> Right(string name) => stack.Children.OfType<W.StackPanel>()
                .SelectMany(p => p.Children.OfType<W.TextBox>()).Where(b => AutomationProperties.GetName(b) == name);
            static void Assert(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException(message);
            }
            var labels = new Immutive.StructuralView.StructureLabels
            {
                ResourceResolver = (key, language) =>
                    key == "EditorLabels.Copy" && language.Name == "fr-FR" ? "Copier" : null
            };
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            using var frForms = FormsGrid.Create(session, parcels, culture: CultureInfo.InvariantCulture, labels: labels, language: fr);
            using var frWpf = WpfGrid.Create(session, parcels, culture: CultureInfo.InvariantCulture, labels: labels, language: fr);
            Assert(frForms.ContextMenuStrip!.Items["Copy"]!.Text == "Copier" &&
                frForms.ContextMenuStrip.Items["Paste"]!.Text == "Paste" &&
                frWpf.ContextMenu!.Items.OfType<W.MenuItem>().Single(i => i.Name == "Copy").Header.Equals("Copier"),
                "Custom UI translations and fallback");
            // Attach the same diagnostic to a read-only computed amount in both editors and grids.
            // 読み取り専用の計算列に対しても、フォームと表の両方で診断を表示し移動する。
            var sample = Shipment.StructureSchema.BeginEdit(shipment);
            var totalId = sample.FieldId(Shipment.StructureFields.Parcels.All().Total);
            string? target = null;
            var totalMode = EditMode.ReadOnly;
            EditAccess Access(EditMember member)
            {
                if (member.Id != totalId) return new(EditMode.Editable);
                target ??= member.Address;
                return new(totalMode);
            }
            using var form = FormsEditor.Create(sample, Access, CultureInfo.InvariantCulture);
            using var view = WpfEditor.Create(sample, Access, CultureInfo.InvariantCulture);
            using var grid = FormsGrid.Create(sample, parcels, Access, CultureInfo.InvariantCulture);
            using var table = WpfGrid.Create(sample, parcels, Access, CultureInfo.InvariantCulture);
            var problem = new EditProblem(target!, "Private total");
            sample.ValidateWith(_ => [problem]);
            Assert(form.TryReveal(problem) && view.TryReveal(problem) && grid.TryReveal(problem) && table.TryReveal(problem),
                "Locate computed field");
            Assert(grid.CurrentCell?.ErrorText == problem.Message, "Computed diagnostic missing");
            totalMode = EditMode.Hidden;
            sample.Refresh();
            Assert(!form.TryReveal(problem) && !view.TryReveal(problem) && !grid.TryReveal(problem) && !table.TryReveal(problem),
                "Hidden field selected");
            var summary = ((FlowLayoutPanel)form.Controls[0]).Controls.OfType<System.Windows.Forms.Label>();
            Assert(summary.Any(label => label.Text.Contains("restricted")) &&
                !summary.Any(label => label.Text.Contains(problem.Message)), "Hidden diagnostic not redacted");
            rightOrders.Measure(new System.Windows.Size(640, 180));
            rightOrders.Arrange(new System.Windows.Rect(0, 0, 640, 180));
            rightOrders.UpdateLayout();
            // Generated column order need not match constructor parameter order.
            // 生成列の順序はコンストラクター引数の順序と異なることがある。
            int addressIndex = leftOrders.Columns.OfType<DataGridViewButtonColumn>().Single().Index;
            W.DataGridColumn addressColumn = rightOrders.Columns.Single(c => Equals(c.Header, leftOrders.Columns[addressIndex].HeaderText));
            leftOrders.CurrentCell = leftOrders.Rows[0].Cells[addressIndex];
            rightOrders.CurrentCell = new W.DataGridCellInfo(rightOrders.Items[0], addressColumn);
            Assert(leftOrders.CurrentCell?.ColumnIndex == addressIndex && rightOrders.CurrentColumn == addressColumn,
                "Selected address column");
            var floor = deliveries.Fields.Orders.ByKey(7).ShipTo.Floor;
            floor.Set(0);
            var issue = deliveries.Problems.Single();
            Assert(issue.Code == "RangeAttribute" && leftOrders.TryReveal(issue) && rightOrders.TryReveal(issue),
                "Open the invalid group in both views");
            floor.Revert();
            Assert(!leftOrders.TryReveal(issue) && !rightOrders.TryReveal(issue), "Ignore corrected targets");
            leftOrders.OpenCurrentGroup()!.FindForm()!.Close();
            System.Windows.Window.GetWindow(rightOrders.OpenCurrentGroup()!)!.Close();
            addressMode = EditMode.Hidden;
            deliveries.Refresh();
            floor.Set(0);
            Assert(!leftOrders.TryReveal(issue) && !rightOrders.TryReveal(issue), "Restricted group");
            floor.Revert();
            addressMode = EditMode.Editable;
            deliveries.Refresh();
            leftOrders.CurrentCell = leftOrders.Rows[0].Cells[addressIndex];
            rightOrders.CurrentCell = new W.DataGridCellInfo(rightOrders.Items[0], rightOrders.Columns[addressIndex]);
            addressColumn = rightOrders.Columns[addressIndex];
            var leftAddress = leftOrders.OpenCurrentGroup() ?? throw new Exception("Missing WinForms detail");
            var rightAddress = rightOrders.OpenCurrentGroup() ?? throw new Exception("Missing WPF detail");
            var city = ((FlowLayoutPanel)leftAddress.Controls[0]).Controls.OfType<FlowLayoutPanel>()
                .SelectMany(p => p.Controls.OfType<TextBox>()).Single(b => b.AccessibleName == "City");
            var remote = ((W.StackPanel)((W.ScrollViewer)rightAddress.Content).Content).Children.OfType<W.StackPanel>()
                .SelectMany(p => p.Children.OfType<W.TextBox>()).Single(b => AutomationProperties.GetName(b) == "City");
            void CheckSinceOpen(int count)
            {
                string suffix = "Changed since opening " + count;
                Assert(leftAddress.FindForm()!.Text.EndsWith(suffix, StringComparison.Ordinal) &&
                    System.Windows.Window.GetWindow(rightAddress)!.Title.EndsWith(suffix, StringComparison.Ordinal),
                    "Independent detail baseline");
            }
            CheckSinceOpen(0);
            city.Text = "Kyoto";
            CheckSinceOpen(1);
            city.Text = "Tokyo";
            CheckSinceOpen(0);
            city.Text = "Kyoto";
            string Summary(int row) => leftOrders.Rows[row].Cells[addressIndex].Value?.ToString() ?? "";
            Assert(remote.Text == "Kyoto" && Summary(0).Contains("Kyoto · HQ"), "Live group summary");
            using var grouped = WpfGrid.CreateView(deliveries, orders.Source, [column], orderView, AddressPolicy, CultureInfo.InvariantCulture);
            filterOrders = true;
            deliveries.Refresh();
            for (int j = 0; j < grouped.Columns.Count; j++)
                Assert(grouped.ColumnFromDisplayIndex(j) == grouped.Columns[j], $"Column after refresh {j}");
            Assert(Summary(0).Contains("Osaka") && leftOrders.Rows[0].HeaderCell.Value?.ToString() == "Multiple"
                && rightOrders.Items.Count == 2 && remote.Text == "Kyoto", "Independent row order");
            deliveries.Fields.Orders.ByKey(8).Price.Set(5m);
            Assert(leftOrders.RowCount == 1 && grouped.Items.Count == 1 && rightOrders.Items.Count == 2 && Summary(0).Contains("Kyoto") &&
                orderView.Rows().Sum(r => r.Fields.Price.Value * r.Fields.Quantity.Value) == 10m, "Linked filter");
            deliveries.Fields.Orders.ByKey(8).Price.Revert();
            filterOrders = false;
            deliveries.Refresh();
            Console.WriteLine("Row views: independent order, grouping, filtered total");
            redact = true;
            deliveries.Refresh();
            Assert(!Summary(0).Contains("HQ"), "Protected summary");
            deliveries.Fields.Orders.Move(7, 1);
            remote.Text = "Kobe";
            Assert(city.Text == "Kobe" && Summary(1).Contains("Kobe"), "Move while open");
            addressMode = EditMode.ReadOnly;
            deliveries.Refresh();
            Assert(city.ReadOnly && remote.IsReadOnly, "Group read only");
            // Replace the open detail, then close the replacement after a row move.
            // 別の行の詳細に切り替え、行を移動してから閉じる。
            leftOrders.CurrentCell = leftOrders.Rows[0].Cells[addressIndex];
            rightOrders.CurrentCell = new W.DataGridCellInfo(rightOrders.Items[0], rightOrders.Columns[addressIndex]);
            var nextLeft = leftOrders.OpenCurrentGroup() ?? throw new Exception("Missing second WinForms detail");
            var nextRight = rightOrders.OpenCurrentGroup() ?? throw new Exception("Missing second WPF detail");
            Assert(leftOrders.CurrentCell?.RowIndex == 0 && rightOrders.CurrentItem == rightOrders.Items[0],
                "Switching details must preserve the new cell");
            deliveries.Fields.Orders.Move(8, 1);
            nextLeft.FindForm()!.Close();
            System.Windows.Window.GetWindow(nextRight)!.Close();
            Assert(leftOrders.CurrentCell == leftOrders.Rows[1].Cells[addressIndex] &&
                rightOrders.CurrentItem == rightOrders.Items[1] && rightOrders.CurrentColumn == rightOrders.Columns[addressIndex],
                "Return to the moved address cell");
            Console.WriteLine("Group navigation: switch and restore moved cell");
            leftAddress = leftOrders.OpenCurrentGroup() ?? throw new Exception("Reopen WinForms detail");
            rightAddress = rightOrders.OpenCurrentGroup() ?? throw new Exception("Reopen WPF detail");
            addressMode = EditMode.Disabled;
            deliveries.Refresh();
            Assert(leftAddress.IsDisposed && !rightAddress.IsEnabled && leftOrders.OpenCurrentGroup() == null,
                "Close restricted details");
            addressMode = EditMode.Hidden;
            deliveries.Refresh();
            Assert(leftOrders.ColumnCount == 3 && rightOrders.Columns.Count == 3, "Hide group");
            addressMode = EditMode.Editable;
            deliveries.Refresh();
            deliveries.Fields.Orders.Move(7, 1);
            leftOrders.ClearSelection();
            foreach (DataGridViewCell cell in leftOrders.Rows[0].Cells)
                if (cell is DataGridViewButtonCell || !cell.ReadOnly) cell.Selected = true;
            Assert(leftOrders.PasteSelection("3\t9\t4") != PasteResult.Applied &&
                deliveries.Fields.Orders.ByKey(8).Quantity.Value == 2, "Group paste");
            Console.WriteLine("Group columns: editing, summary, row move, read only, redaction");
            void SelectPrices(int height = 2, int width = 2)
            {
                // Realize the grid before addressing WPF's virtualized cell selection.
                // WPF の仮想化されたセルを選択する前に、表示列を確定する。
                rightGrid.Measure(new System.Windows.Size(640, 200));
                rightGrid.Arrange(new System.Windows.Rect(0, 0, 640, 200));
                rightGrid.UpdateLayout();
                leftGrid.ClearSelection();
                rightGrid.SelectedCells.Clear();
                for (int i = 0; i < height; i++)
                    for (int j = 1; j <= width; j++)
                    {
                        leftGrid.Rows[i].Cells[j].Selected = true;
                        var column = rightGrid.ColumnFromDisplayIndex(j);
                        Assert(column.DisplayIndex == j && column == rightGrid.Columns[j] &&
                            rightGrid.Items.IndexOf(rightGrid.Items[i]) == i, $"Grid coordinate {i},{j}");
                        rightGrid.SelectedCells.Add(new W.DataGridCellInfo(rightGrid.Items[i], column));
                    }
                Assert(rightGrid.SelectedCells.Count == height * width, "Distinct selected cells");
            }

            Assert(leftGrid.ColumnCount == 4 && rightGrid.Columns.Count == 4, "Grid shape");
            SelectPrices();
            const string before = "5\t2\r\n6\t1";
            const string after = "12\t3\r\n8\t4";
            Assert(leftGrid.CopySelection() == before && rightGrid.CopySelection() == before, "Display order");
            void WpfClick(W.MenuItem item) => item.RaiseEvent(new System.Windows.RoutedEventArgs(W.MenuItem.ClickEvent));
            W.MenuItem Command(string name) => wpfMenu.Items.OfType<W.MenuItem>().Single(item => item.Name == name);
            formsMenu.Items["SelectAll"]!.PerformClick();
            WpfClick(Command("SelectAll"));
            const string full = "7\t5\t2\t10\r\n8\t6\t1\t6";
            Assert(leftGrid.CopySelection() == full && rightGrid.CopySelection() == full, "Keys and calculated totals");
            SelectPrices(1, 1);
            Assert(leftGrid.PasteSelection(after) == PasteResult.Applied, "Expand from one cell");
            SelectPrices();
            Assert(rightGrid.CopySelection() == after && rightGrid.PasteSelection("7") == PasteResult.Applied &&
                leftGrid.CopySelection() == "7\t3\r\n8\t4", "Shrink without tiling");
            WpfClick(resetItem);
            Assert(!session.HasChanges, "Custom WPF menu");
            SelectPrices(1, 2);
            Assert(rightGrid.PasteSelection("9\r\n10") == PasteResult.Applied, "Replace row with column");
            SelectPrices();
            Assert(leftGrid.CopySelection() == "9\t2\r\n10\t1", "Only source footprint changes");
            formsMenu.Items[formsMenu.Items.Count - 1].PerformClick();
            Assert(!session.HasChanges, "Custom Forms menu");
            SelectPrices(1, 1);
            Assert(leftGrid.PasteSelection("10\n11\n12") == PasteResult.Shape &&
                rightGrid.PasteSelection("10\t2\t3") == PasteResult.Denied &&
                leftGrid.PasteSelection("9\t1\n7") == PasteResult.Shape &&
                rightGrid.PasteSelection("8\t1\n9\tx") == PasteResult.Invalid &&
                !session.HasChanges, "No clipping or partial writes");
            SelectPrices();
            allowCopy = false;
            session.Refresh();
            Assert(leftGrid.CopySelection() == null && rightGrid.CopySelection() == null, "Copy permission");
            allowCopy = true;
            session.Refresh();
            if (args.Contains("--clipboard"))
            {
                // Only the disposable Windows runner opts in to replacing its clipboard.
                // 使い捨ての Windows ランナーでのみクリップボードの書き換えを有効にする。
                formsMenu.Items["Copy"]!.PerformClick();
                Assert(System.Windows.Clipboard.GetText() == before, "Read WinForms clipboard in WPF");
                System.Windows.Clipboard.SetText(after);
                SelectPrices(1, 1);
                formsMenu.Items["Paste"]!.PerformClick();
                SelectPrices();
                Assert(rightGrid.CopySelection() == after, "Read WPF clipboard in WinForms");
                Clipboard.SetText("sentinel");
                WpfClick(Command("Copy"));
                Assert(Clipboard.GetText() == after, "Read WPF menu copy in WinForms");
                Clipboard.SetText(before);
                SelectPrices(1, 1);
                WpfClick(Command("Paste"));
                SelectPrices();
                Assert(leftGrid.CopySelection() == before, "Read WinForms clipboard in WPF menu");
                session.Revert();
                Console.WriteLine("Windows clipboard: WinForms <-> WPF");
            }
            Assert(leftGrid.PasteSelection("12\t3\r\n8\tx") == PasteResult.Invalid &&
                !session.HasChanges && rightGrid.CopySelection() == before, "No partial writes");
            Assert(rightGrid.PasteSelection(after + "\r\n") == PasteResult.Applied &&
                leftGrid.CopySelection() == after && Left("Total").First().Text == "36", "WPF to WinForms");
            mode = EditMode.ReadOnly;
            session.Refresh();
            Assert(leftGrid.PasteSelection(before) == PasteResult.Denied &&
                rightGrid.CopySelection() == after, "Protected rectangle");
            mode = EditMode.Editable;
            session.Refresh();
            Assert(leftGrid.PasteSelection(before) == PasteResult.Applied &&
                !session.HasChanges && rightGrid.CopySelection() == before, "WinForms to WPF");
            leftGrid.Rows[0].Cells[0].Selected = true;
            Assert(leftGrid.CopySelection() == null, "Reject non-rectangular selection");
            leftGrid.ClearSelection();
            leftGrid.Rows[0].Cells[0].Selected = true;
            Assert(leftGrid.PasteSelection("99") != PasteResult.Applied, "Protect key");
            session.Fields.Parcels.Move(8, 0);
            SelectPrices();
            Assert(rightGrid.CopySelection() == "6\t1\r\n5\t2", "Row order");
            Assert(leftGrid.PasteSelection(after) == PasteResult.Applied &&
                session.Fields.Parcels.ByKey(8).Price.Value == 12m, "Stable row keys");
            session.Revert();
            Console.WriteLine("Desktop grids: 2x2 TSV, rollback, permissions, row order");
            Assert(Left("Id").First().ReadOnly && Right("Total").First().IsReadOnly, "Key or calculation editable");
            Left("Price").First().Text = "12";
            Assert(Right("Price").First().Text == "12" && Right("Total").First().Text == "24" &&
                shipment.Parcels[0].Price == 5 && session.HasChanges, "WinForms to WPF");
            var row = (W.StackPanel)Right("Price").First().Parent;
            Assert(row.Children.OfType<W.TextBlock>().Any(t => t.Text.Contains("Original 5")), "Original missing");
            row.Children.OfType<W.Button>().Single().RaiseEvent(new System.Windows.RoutedEventArgs(W.Button.ClickEvent));
            Assert(!session.HasChanges && Left("Price").First().Text == "5", "Field undo");
            Right("Price").Last().Text = "1e-";
            Assert(Left("Price").Last().Text == "1e-" && session.HasInvalidInput, "Incomplete input");
            Right("Price").Last().Text = "17";
            Assert(!session.HasInvalidInput && Left("Price").Last().Text == "17", "Correction");
            session.Fields.Window.Start.Set(20);
            var interval = session.Problems.First(p => p.Code == "InvalidRange");
            Assert(forms.TryReveal(interval) && wpf.TryReveal(interval), "Find invalid interval");
            session.Revert();
            var quantity = session.Fields.Parcels.ByKey(7).Quantity;
            quantity.Set(0);
            var invalid = session.Problems.Single();
            Assert(leftGrid.TryReveal(invalid) && rightGrid.TryReveal(invalid), "Find invalid cell");
            quantity.Revert();
            Assert(!leftGrid.TryReveal(invalid) && !rightGrid.TryReveal(invalid), "Corrected row");
            session.Fields.Fee.Set(-1m);
            Assert(((W.StackPanel)Right("Fee").Single().Parent).Children.OfType<W.TextBlock>()
                .Any(t => t.Text.Contains("Negative fee") && t.Text.Contains("Fee too small") && t.Text.Contains("Review fee")),
                "Missing simultaneous diagnostics");
            var feeProblems = session.Problems.ToArray();
            Assert(feeProblems.Length == 3 && feeProblems.All(p => forms.TryReveal(p) && wpf.TryReveal(p)), "Find fee diagnostics");
            session.Revert();
            Assert(!feeProblems.Any(p => forms.TryReveal(p) || wpf.TryReveal(p)), "Corrected fee");
            session.Fields.Parcels.ByKey(7).Price.Set(9m);
            Assert(Left("Price").First().Text == "9" && Right("Price").First().Text == "9", "External write");
            mode = EditMode.ReadOnly;
            session.Refresh();
            Assert(Left("Price").First().ReadOnly && Right("Price").First().IsReadOnly, "Read only");
            mode = EditMode.Disabled;
            session.Refresh();
            Assert(!Left("Price").First().Enabled && !Right("Price").First().IsEnabled, "Disabled");
            mode = EditMode.Hidden;
            session.Refresh();
            Assert(leftGrid.ColumnCount == 3 && rightGrid.Columns.Count == 3, "Hidden column");
            Assert(!Left("Price").Any() && !Right("Price").Any(), "Hidden");
            mode = EditMode.Editable;
            session.Refresh();
            Assert(!session.CommitAsync((_, _) => Task.FromResult<Shipment?>(null)).GetAwaiter().GetResult()
                && session.HasChanges, "Rejected save");
            Assert(session.CommitAsync((v, _) => Task.FromResult<Shipment?>(v)).GetAwaiter().GetResult()
                && !session.HasChanges, "Save");
            Left("Price").First().Text = "13";
            session.Revert();
            Assert(Right("Price").First().Text == "9", "New baseline");
            var detached = Right("Price").First();
            wpf.Dispose();
            session.Fields.Parcels.ByKey(7).Price.Set(11m);
            Assert(detached.Text == "9" && Left("Price").First().Text == "11", "Detach");
            forms.Dispose();
            session.Refresh();
            Console.WriteLine("WinForms + WPF: 5 -> 12 -> 5 -> 9 (saved)");
            // Both tabs use one session. A custom control can move a row out of the current view.
            // 同じセッションを使い、独自入力で行が表示対象から外れる場合を検査する。
            var large = Shipment.StructureSchema.BeginEdit(new Shipment(new(1, 2),
                [.. Enumerable.Range(1, 10000).Select(i => new Parcel(i, i, 1))], 0m, null));
            var query = large.RowView(f => f.Parcels, r => r.Price.Value, descending: true,
                filter: r => r.Price.Value > 9950, group: r => r.Price.Value > 9975 ? "A" : "B");
            using var nativeTabs = new TabControl();
            nativeTabs.TabPages.Add("Grid");
            nativeTabs.TabPages.Add("Price");
            using var native = FormsGrid.CreateView(large, parcels, [], query);
            nativeTabs.TabPages[0].Controls.Add(native);
            var amount = new NumericUpDown { Maximum = 10000, Value = 10000 };
            nativeTabs.TabPages[1].Controls.Add(amount);
            var windowsTabs = new W.TabControl();
            using var managed = WpfGrid.CreateView(large, parcels, [], query);
            var slider = new W.Slider { Maximum = 10000, Value = 10000 };
            windowsTabs.Items.Add(new W.TabItem { Header = "Grid", Content = managed });
            windowsTabs.Items.Add(new W.TabItem { Header = "Price", Content = slider });
            var tracked = large.Fields.Parcels.ByKey(10000).Price;
            amount.ValueChanged += (_, _) => { if (tracked.Value != amount.Value) tracked.Set(amount.Value); };
            slider.ValueChanged += (_, _) => { if (tracked.Value != (decimal)slider.Value) tracked.Set((decimal)slider.Value); };
            large.Changed += (_, _) =>
            {
                amount.Value = tracked.Value;
                slider.Value = (double)tracked.Value;
            };
            void CheckRows(int count, int firstId) =>
                Assert(native.RowCount == count && managed.Items.Count == count &&
                    query.Rows().First().Key == firstId && native.Rows[0].HeaderCell.Value?.ToString() == "A" &&
                    large.Original.Parcels[^1].Price == 10000m, "Filtered native grids");
            CheckRows(50, 10000);
            nativeTabs.SelectedIndex = 1;
            amount.Value = 1;
            nativeTabs.SelectedIndex = 0;
            CheckRows(49, 9999);
            Assert(slider.Value == 1, "Custom slider follows numeric input");
            windowsTabs.SelectedIndex = 1;
            slider.Value = 2;
            Assert(tracked.Value == 2 && amount.Value == 2, "Custom input targets original row");
            slider.Value = 10000;
            windowsTabs.SelectedIndex = 0;
            CheckRows(50, 10000);
            Assert(!large.HasChanges, "Reset by value");
            Console.WriteLine("Windows: 10000 parcels, two tabs, custom controls, filtered views");

            // Nested tables use the forms fallback. Product 7 exists in both depots.
            // ネストはフォームで表示し、倉庫ごとに同じ商品番号を使う。
            var nested = Dispatch.StructureSchema.BeginEdit(new Dispatch([
                new(1, [new(7, "Pen", 5m, 1)]), new(2, [new(7, "Bag", 3m, 1)])]));
            using var nestedForms = FormsEditor.Create(nested, culture: CultureInfo.InvariantCulture);
            using var nestedWpf = WpfEditor.Create(nested, culture: CultureInfo.InvariantCulture);
            var prices = ((FlowLayoutPanel)nestedForms.Controls[0]).Controls.OfType<FlowLayoutPanel>()
                .SelectMany(p => p.Controls.OfType<TextBox>()).Where(b => b.AccessibleName == "Price").ToArray();
            var targets = ((W.StackPanel)((W.ScrollViewer)nestedWpf.Content).Content).Children.OfType<W.StackPanel>()
                .SelectMany(p => p.Children.OfType<W.TextBox>()).Where(b => AutomationProperties.GetName(b) == "Price").ToArray();
            prices[1].Text = "17";
            Assert(targets[0].Text == "5" && targets[1].Text == "17" &&
                nested.Fields.Depots.ByKey(2).Products.ByKey(7).Price.Value == 17, "Nested duplicate keys");
            targets[1].Text = "3";
            Assert(!nested.HasChanges && prices[1].Text == "3", "Nested reset");
            Console.WriteLine("Windows: nested forms preserve depot and product identity");
        }
    }
}
