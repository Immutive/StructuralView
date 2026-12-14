using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Immutive.StructuralView;
using OrderExample;

var before = new Order(new(1200m), [new(7, 100m, 1), new(8, 25.1m, 1)]);
var after = new Order(new(1500.5m), [new(8, 25.4m, 1), new(7, 50m, 2)]);
var fields = Order.StructureFields;
var chosen = Order.StructureSchema.Select(fields.Shipping.Cost, fields.Lines.All().UnitPrice);
var comparison = chosen.Compare(before, after);

var ja = CultureInfo.GetCultureInfo("ja-JP");
var en = CultureInfo.GetCultureInfo("en-US");
var customer = new StructureStyle { UICulture = ja, Culture = ja, NumberFormat = "N0", PathSeparator = "・" }
    .WithMember<Order>("Lines", new StructureItemStyle().WithKeyFormat<int>((id, _) => $"明細 {id}"))
    .WithMember<Order>("Shipping", new() { Hidden = true });
var staff = new StructureStyle { UICulture = en, Culture = en, NumberFormat = "N2", PathSeparator = " / " }
    .WithMember<Order>("Lines", new StructureItemStyle().WithKeyFormat<int>((id, _) => $"Line {id}"))
    .WithMember<Order>("Shipping", new() { Flatten = true, FlattenSeparator = " / " });

// 1. ツリー部品。項目の親子関係をそのままアプリの型へ写す。
var root = comparison.After.ForDisplay(customer);
var items = root is null ? [] : root.Children.Select(Screens.ToItem).ToArray();
Check(items.Length == 1 && items[0].Caption == "明細");
Check(items[0].Children is [{ Caption: "明細 8" }, { Caption: "明細 7" }]);

// 2. 差分一覧。表示用に書式を変えても元の比較結果を使う。
var changes = comparison.ForDisplay(customer);
var rows = Screens.Rows(changes).ToArray();
Check(rows is [{ Label: "明細 8", Before: "25", After: "25" },
               { Label: "明細 7", Before: "100", After: "50" }]);
Check(rows[0].Status.Contains("表示値一致"));
Check(changes is { HiddenChangeCount: 1, ChangeCount: 4 } && changes.ChangeCount == comparison.Changes.Count());
Check(comparison.Changes.Count(c => c.Kind == StructureChangeKind.Reordered) == 1);

// 3. 配送担当者のカード。送料の親を省いて英語で表示。
var office = comparison.ForDisplay(staff);
var fee = office.After!.Children.Single(n => n.GetSourcePath() is
    [{ MemberId: nameof(Order.Shipping) }, { MemberId: nameof(ShippingOptions.Cost) }]);
var oldFee = office.GetCounterpart(fee)!;
Check(fee.Name == "Delivery / Shipping fee" && oldFee.Text == "1,200.00" && fee.Text == "1,500.50");
Check(office.HiddenChangeCount == 0);
var precise = Screens.Rows(office).ToArray();
Check(precise[0] is { Before: "25.10", After: "25.40" });

// 4. 別システムへ渡す小数の単価。表示用の文字列は解析しない。
var prices = Screens.Prices(comparison.After).ToArray();
Check(prices is [{ LineId: 8, UnitPrice: 25.4m }, { LineId: 7, UnitPrice: 50m }]);
Check(Screens.Prices(comparison.Before).First(x => x.LineId == 8).UnitPrice == 25.1m);
var json = JsonSerializer.Serialize(prices);
Check(JsonSerializer.Deserialize<Price[]>(json)!.SequenceEqual(prices));

Console.WriteLine($"変更 {changes.ChangeCount} 件、うち非表示 {changes.HiddenChangeCount} 件");
foreach (var row in rows) Console.WriteLine(row);
Console.WriteLine($"{fee.Name}  {oldFee.Text} → {fee.Text}");
Console.WriteLine(json);

// 追加・削除は元の明細単位で数える。画面ではその明細の単価まで開ける。
var replaced = new Order(after.Shipping, [new(7, 50m, 2), new(9, 70m, 1)]);
var swap = chosen.Compare(after, replaced).ForDisplay(customer);
var extra = Screens.Rows(swap).ToArray();
foreach (var row in extra) Console.WriteLine(row);
Check(extra.Any(r => r.Label == "明細 9" && r.Before is null && r.After == "70" && r.Status == "追加"));
Check(extra.Any(r => r.Label == "明細 8" && r.Before == "25" && r.After is null && r.Status == "削除"));

Check(swap.ChangeCount == 2 && extra.Length == 2);
var hidePrice = new StructureStyle { UICulture = ja }
    .WithMember<Line>(nameof(Line.UnitPrice), new() { Hidden = true });
var reduced = new Order(after.Shipping, [after.Lines[1]]);
foreach (var result in new[] { Order.StructureSchema.Compare(after, reduced), Order.StructureSchema.Compare(reduced, after) })
{
    var partial = result.ForDisplay(hidePrice);
    Check(partial is { ChangeCount: 1, PartiallyVisibleChangeCount: 1, HiddenChangeCount: 0 });
    Check(result.RenderMarkdown(hidePrice).Contains("一部表示の差分は1件"));
    Check(result.RenderHtml(hidePrice).Contains("一部表示の差分は1件"));
}

// HTML は表示用データを受け取るアプリの実装例。単価の記録は数値のまま渡す。
var staffItems = comparison.After.ForDisplay(staff)!.Children.Select(Screens.ToItem).ToArray();
var preview = Preview.Render(items, staffItems, rows, precise, changes, oldFee, fee, json, extra);
Check(preview.Contains("明細 8") && preview.Contains("25.40") && preview.Contains("1,500.50"));
Check(!preview.Contains("{{"));
if (args is [var file]) File.WriteAllText(file, preview);

static void Check(bool valid, [CallerArgumentExpression(nameof(valid))] string? condition = null)
{
    if (!valid) throw new InvalidOperationException(condition);
}
