using System.Globalization;
using System.Net;
using OrderExample;
using Immutive.StructuralView;

var before = OrderCase.Before();
var after = OrderCase.After();

var schema = Order.StructureSchema;
var fields = Order.StructureFields;
var line = fields.Lines.ByKey(7);
var selected = schema.Select(fields.Shipping.Cost, line.UnitPrice, line.Subtotal);

StructureTree tree = selected.Read(after);
var comparison = selected.Compare(before, after);

var ja = CultureInfo.GetCultureInfo("ja-JP");
var en = CultureInfo.GetCultureInfo("en-US");
var japanese = new StructureStyle { UICulture = ja, Culture = ja, PathSeparator = "・" };
var english = new StructureStyle { UICulture = en, Culture = en };
var markdown = comparison.RenderMarkdown(japanese);
var html = comparison.RenderHtml(english);

StructureDisplayTree current = tree.ForDisplay(japanese);
var customer = japanese.WithMember<Order>(nameof(Order.Shipping), new() { Hidden = true });
var screen = comparison.ForDisplay(customer);
var price = screen.After.Values.Single();
var previous = screen.GetCounterpart(price);
Console.WriteLine($"{price.DisplayPath}  {previous?.Text} → {price.Text}  {price.Status}");
Require(current.Root!.Children.Count == 2 && current.Values.Count() == 3, "表示用ツリーの探索");
Require(screen.ChangeCount == 2 && screen.HiddenChangeCount == 1 &&
    price.DisplayPath == "明細・7・単価" && previous?.Text == "100" && price.Text == "50" &&
    price.Status == "変更", "購入者に表示する差分");

var treeMarkdown = comparison.RenderMarkdown(japanese with { Layout = new StructureLayout.Tree() });
var grouped = comparison.RenderHtml(japanese with { Layout = new StructureLayout.Grouped() });
var wide = japanese with { Layout = new StructureLayout.Flat(StructureTableShape.Wide) };
var vertical = japanese with { Layout = new StructureLayout.Flat(StructureTableShape.Long) };
var byLine = japanese with { Layout = new StructureLayout.Grouped(StructureTableShape.Wide) { Depth = 2 } };
var byShipping = japanese.WithMember<Order>(nameof(Order.Shipping), new() { Order = 1 });
var table = comparison.RenderMarkdown(byShipping);
Require(treeMarkdown.Contains("送料") && grouped.Contains("<table") &&
    table.IndexOf("配送・送料", StringComparison.Ordinal) < table.IndexOf("明細・7・単価", StringComparison.Ordinal),
    "同じ差分の配置変更");

Require(comparison.After.RenderHtml(wide).Contains(">50</td>") &&
    comparison.RenderMarkdown(vertical).Contains("| 7 | 単価 | 100 | 50 | 変更 |") &&
    comparison.After.RenderMarkdown(byLine).Contains("### 明細・7"), "明細を表にする");

Console.Write(markdown);
if (args.Length == 1)
{
    Directory.CreateDirectory(args[0]);
    OrderLayouts.Write(args[0]);
    File.WriteAllText(Path.Combine(args[0], "order.md"), markdown);
    File.WriteAllText(Path.Combine(args[0], "order.html"), html);
}

Require(tree.Values.Select(v => v.Value).SequenceEqual([1500.5m, 50m, 100m]), "明細 7 の取得");
Require(comparison.Changes.Count() == 2, "送料と単価の 2 件");
Require(markdown.Contains("配送・送料") && markdown.Contains("明細・7・単価"), "日本語の経路");
Require(WebUtility.HtmlDecode(html).Contains("Delivery / Shipping fee"), "英語の経路");

// 仕入れ原価を除外し、単価はプロパティ名と独立した ID で参照する。
var stored = new StoredOrder([new(7, 100m, 60m)]);
var storedValues = StoredOrder.StructureSchema.Read(stored).Values.ToArray();
Require(storedValues.Length == 2 && storedValues.Any(v => v is
    { Path: [{ MemberId: "Lines" }, { Key: 7 }, { MemberId: "price" }], Value: 100m }), "明細のキーと単価の ID");

// 伝票番号を先に表示し、送料には言語に応じた名前と共通の数値書式を使う。
var notice = ShippingNotice.StructureSchema.Read(new ShippingNotice(1200m, "X7"));
var slip = notice.RenderMarkdown(japanese);
Require(slip.Contains("No.") && slip.Contains("送料") && slip.Contains("1,200.00") &&
    slip.IndexOf("No.", StringComparison.Ordinal) < slip.IndexOf("送料", StringComparison.Ordinal) &&
    notice.RenderHtml(english).Contains("Shipping fee"), "配送伝票の表示名と順序");

// 入力を渡さずに選択画面の表示言語を切り替える。
var cost = schema.GetField<decimal>(nameof(Order.Shipping), nameof(ShippingOptions.Cost));
var group = schema.GetParent(cost.Info)!;
Require(group.GetDisplayName(ja) == "配送" && group.GetDisplayName(en) == "Delivery", "親の翻訳");
var saved = selected.SaveSelection();
var restored = schema.RestoreSelection(saved);
var replay = restored.Compare(before, after);
Require(replay.RenderHtml(english) == html && replay.RenderMarkdown(japanese) == markdown, "別言語での復元");

// 表示文字列に対する条件と、値そのものに対する条件を使い分ける。
var lines = fields.Lines;
var display = japanese with { NumberFormat = "N2" };
var byText = lines.WhereDisplayValue(lines.UnitPrice, display, text => text == "100.00");
var byValue = lines.Where(lines.UnitPrice, amount => amount >= 100m);
foreach (var row in new[] { byText, byValue })
{
    var result = schema.Select(row.UnitPrice).Compare(before, after);
    var change = result.Changes.Single();
    Require(Equals(change.Before?.Value, 100m) && Equals(change.After?.Value, 50m), "片側が一致した行");
}

// 変更の件数だけが必要な場合は、その場で数える。
var counter = new ChangeCounter();
selected.VisitChanges(before, after, ref counter);
Require(counter.Count == 2, "一度の走査で変更を数える");

// 配列と読み取り専用リストの選択を、生成した定義と手書きの定義で共有する。
AdjustmentExample.Check(Adjustments.StructureSchema);
AdjustmentExample.Check(AdjustmentExample.Define());

StockExample.CheckManual();

static void Require(bool ok, string operation)
{
    if (!ok) throw new InvalidOperationException(operation);
}

internal struct ChangeCounter : IStructureChangeVisitor
{
    public int Count { get; private set; }

    public bool Modified<TValue>(in StructureVisitPath path, TValue before, TValue after)
    {
        Count++;
        return true;
    }

    public bool Structural(StructureChange change)
    {
        Count++;
        return true;
    }
}
