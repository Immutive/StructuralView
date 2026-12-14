using System.Globalization;
using Immutive.StructuralView;
using OrderExample;

var fields = Order.StructureFields;
var unitPrice = fields.Lines.ByKey(7).UnitPrice;
var view = Order.StructureView.Select(fields.Shipping.Cost, unitPrice);
var comparison = view.Compare(OrderCase.Before(), OrderCase.After());

var ja = CultureInfo.GetCultureInfo("ja-JP");
var style = new StructureStyle { UICulture = ja, Culture = ja, PathSeparator = "・" };
var shipping = comparison.Changes.Single(c => c.Path[0].MemberId == "Shipping");
var customer = style with { HiddenPaths = [shipping.Path] };

var display = comparison.Project(customer);
foreach (var row in display.Rows)
{
    if (row.ChangeKind is null) continue;
    Console.WriteLine($"{row.Name}  {row.Before.Text} → {row.After.Text}  {row.Status}");
    Console.WriteLine($"  {row.After.Path}  深さ {row.After.Depth}");
}
foreach (var note in display.Notes) Console.WriteLine(note);

var en = CultureInfo.GetCultureInfo("en-US");
var englishTree = style with { UICulture = en, Culture = en, Layout = StructureLayout.Tree };
var shippingRow = comparison.After.Project(englishTree).Rows.Single(r => shipping.Path.Equals(r.Value.Path));
Console.WriteLine($"{shippingRow.Name}  {shippingRow.Value.Text}");
Console.WriteLine($"元の変更は {comparison.Changes.Count()} 件");

if (comparison.Changes.Count() != 2 || display.Notes.Count != 1 ||
    display.Rows.Single(r => r.ChangeKind.HasValue) is not
        { Name: "明細・7・単価", Before.Text: "100", After.Text: "50", Status: "変更" } ||
    shippingRow.Value.Text != "1,500.50")
    throw new InvalidOperationException("表示した値が一致しません。");

if (!args.Contains("--measure")) return;
const int size = 512;
var before = new Order(new(0), Enumerable.Range(0, size).Select(i => new Line(i, i, 1)).ToArray());
foreach (var count in new[] { 8, size })
{
    var after = new Order(new(0), before.Lines.Select(l => l.Id < count ? l with { UnitPrice = l.UnitPrice + 1 } : l).ToArray());
    var pair = Order.StructureView.Select(fields.Lines.All().UnitPrice).Compare(before, after);
    if (pair.Changes.Count() != count) throw new InvalidOperationException();
    var rows = pair.Project(style);
    if (rows.Rows.Count(r => r.ChangeKind.HasValue) != count) throw new InvalidOperationException();
    Console.WriteLine($"512 行中 {count} 件の変更。表示は {rows.Rows.Count} 行");
    Measure("Markdown", () => pair.RenderMarkdown(style).Length);
    Measure("Project", () => pair.Project(style).Rows.Count);
    Measure("Reuse", () =>
    {
        int length = 0;
        for (int i = 0; i < rows.Rows.Count; i++) length += rows.Rows[i].After.Text.Length;
        return length;
    });
}

static void Measure(string label, Func<int> operation)
{
    const int n = 20;
    for (var i = 0; i < n; i++) _ = operation();
    var start = GC.GetAllocatedBytesForCurrentThread();
    int result = 0;
    for (var i = 0; i < n; i++) result += operation();
    long bytes = (GC.GetAllocatedBytesForCurrentThread() - start) / n;
    if (result == 0) throw new InvalidOperationException();
    Console.WriteLine($"{label} {bytes} B");
}
