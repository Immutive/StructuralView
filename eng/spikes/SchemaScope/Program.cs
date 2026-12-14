using Immutive.StructuralView;

var before = new Order([new(7, 100, 2), new(8, 300, 3)], "Pickup");
var after = new Order([new(7, 100, 2), new(8, 400, 3)], "Pickup");
List<int> keysRead = [];
List<int> taxesRead = [];

// ① 単価だけを項目に持つ定義。既存 API では Define で明示的に組み立てる。
var orders = DefineOrder(priceOnly: false);
var priceList = DefineOrder(priceOnly: true);
var prices = priceList.Repeat<Line>("Lines");
var unitPrice = prices.Element.Field<int>("Price");
StructureField<Line, int> tax = null!;
var taxed = priceList.Extend(prices, "tax", b => tax = b.Scalar("Tax", Tax));
var seven = prices.ByKey(7);
var quote = taxed.Select(seven.Get(unitPrice), seven.Get(tax));

// ②③ 同じ注文定義に対して、全明細または明細 7 の単価だけを読む。
var lines = orders.Repeat<Line>("Lines");
var price = lines.Element.Field<int>("Price");
var allPrices = orders.Select(lines.All().Get(price));
var onePrice = orders.Select(lines.ByKey(7).Get(price));

Check(priceList.GetFields().Single().KeyType == typeof(int));
Check(priceList.GetDescendants().Single(f => f.Kind == StructureFieldKind.Scalar).MemberId == "Price");
var original = Snapshot(orders);
var removed = original.Compare(Snapshot(priceList));
Check(removed.Count == 3 && removed.All(d => d.Kind == StructureDefinitionChangeKind.Removed));
Check(Snapshot(priceList).Compare(Snapshot(taxed)).Single().Kind == StructureDefinitionChangeKind.Added);
Reject<InvalidOperationException>(() => priceList.SaveSelection());
foreach (var selected in new[] { allPrices, onePrice })
{
    Check(selected.GetFields().Any(f => f.MemberId == "Note"));
    Check(selected.GetDescendants().Any(f => f.MemberId == "Subtotal"));
    Check(original.Compare(Snapshot(selected)).Count == 0);
    Reject<InvalidOperationException>(() => selected.Extend(lines, "tax", b => b.Scalar("Tax", Tax)));
}
Check(keysRead.Count == 0 && taxesRead.Count == 0);
Values(quote, 100, 10);
Check(keysRead.SequenceEqual([7, 8]) && taxesRead.SequenceEqual([7]));
Check(!quote.Compare(before, after).HasChanges);
Console.WriteLine("① 単価の定義に税額を追加。明細 7 の単価 100、税額 10。照合には 7 と 8 を使用。");

foreach (var schema in new[] { priceList, allPrices, orders.RestoreSelection(allPrices.SaveSelection()) })
{
    Values(schema, 100, 300);
    var change = schema.Compare(before, after).Changes.Single();
    Check(change.Before!.Value is 300 && change.After!.Value is 400);
}
Check(allPrices.SaveSelection() != onePrice.SaveSelection());
Values(onePrice, 100);
Check(!onePrice.Compare(before, after).HasChanges);
Values(orders.RestoreSelection(onePrice.SaveSelection()), 100);
Values(taxed.RestoreSelection(quote.SaveSelection()), 100, 10);
Reject<ArgumentException>(() => priceList.RestoreSelection(quote.SaveSelection()));
Console.WriteLine("② 全明細の単価は ① の追加前と同じ。8 が 300 → 400。③ 7 だけなら変更なし。");

// 項目ごとに明細を変える例。税額は小計と同じ 8 にだけ追加する。
var subtotal = lines.Element.Field<int>("Subtotal");
var price7 = lines.ByKey(7).Get(price);
var eight = lines.ByKey(8);
var subtotal8 = eight.Get(subtotal);
var mixed = orders.Select(price7, subtotal8);
Values(mixed, 100, 900);
StructureField<Line, int> orderTax = null!;
var withTax = orders.Extend(lines, "tax", b => orderTax = b.Scalar("Tax", Tax));
taxesRead.Clear();
Values(withTax.RestoreSelection(mixed.SaveSelection()), 100, 900);
Check(taxesRead.Count == 0);
Values(withTax.Select(price7, subtotal8, eight.Get(orderTax)), 100, 900, 30);
Check(taxesRead.SequenceEqual([8]));
Console.WriteLine("7 の単価と 8 の小計を復元。税額は明示した 8 だけ計算。");

StructureSchema<Order> DefineOrder(bool priceOnly)
{
    var line = StructureSchema.Define<Line>("line", b =>
    {
        b.Scalar("Price", x => x.Price);
        if (priceOnly) return;
        b.Scalar("Id", x => x.Id);
        b.Scalar("Subtotal", x => x.Price * x.Quantity);
    });
    return StructureSchema.Define<Order>("orders", b =>
    {
        b.Repeat("Lines", x => x.Lines, x => { keysRead.Add(x.Id); return x.Id; }, line, policyId: "line-id");
        if (!priceOnly) b.Scalar("Note", x => x.Note);
    });
}

int Tax(Line line)
{
    taxesRead.Add(line.Id);
    return line.Price / 10;
}
void Values(StructureSchema<Order> schema, params int[] expected)
    => Check(schema.Read(before).Values.Select(v => (int)v.Value!).SequenceEqual(expected));
static StructureDefinitionSnapshot Snapshot(StructureSchema<Order> schema)
    => StructureDefinitionSnapshot.FromJson(schema.ExportStructure(t => t.FullName ?? t.Name).ToJson());
static void Check(bool ok, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ok))] string? assertion = null)
{
    if (!ok) throw new Exception($"Unexpected result for {assertion}");
}
static void Reject<TException>(Action run) where TException : Exception
{
    try { run(); }
    catch (TException) { return; }
    throw new Exception($"Expected {typeof(TException).Name}");
}

sealed record Order(IReadOnlyList<Line> Lines, string Note);
sealed record Line(int Id, int Price, int Quantity);
