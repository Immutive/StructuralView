using Immutive.StructuralView;

var lines = Order.StructureFields.Lines;
var calls = 0;
var quote = Order.StructureSchema.Extend(lines.Source, Pricing.StructureSchema,
    line => { calls++; return new Pricing(line); }, out var pricing);
var line7 = lines.ByKey(7);
var subtotal = pricing.Get(Pricing.StructureFields.Subtotal);
var total = pricing.Get(Pricing.StructureFields.Total);
var selected = quote.Select(line7.Quantity, line7.Get(subtotal), line7.Get(total));
var before = new Order([new(7, 2, 100m), new(8, 1, 20m)]);
var after = new Order([new(8, 1, 20m), new(7, 3, 100m)]);
_ = quote.Select(line7.Quantity).Read(before).Values.Single().Value;
if (calls != 0) throw new Exception("Unexpected calculation");
var changes = quote.RestoreSelection(selected.SaveSelection()).Compare(before, after).Changes.ToArray();
foreach (var change in changes) Console.WriteLine($"{change.Before!.Value} → {change.After!.Value}");
if (changes.Length != 3 || calls != 2) throw new Exception($"Count {changes.Length}, calls {calls}");

if (!changes.Any(c => Equals(c.Before!.Value, 220m) && Equals(c.After!.Value, 330m)))
    throw new Exception("Wrong total");

// 同じ計算モデルを単独の明細にも適用する。
// Reuse the calculation for a single line outside the order.
var single = lines.Source.Element.Extend(Pricing.StructureSchema,
    line => new Pricing(line), out var standalone);
var amount = single.Select(standalone.Get(Pricing.StructureFields.Total));
var diff = amount.Compare(before.Lines[0], after.Lines[1]).Changes.Single();
if (!Equals(diff.After!.Value, 330m)) throw new Exception("Wrong root total");

// タプルで返した項目を追加後も使う。選択した計算だけが入力を読む。
// Keep both fields after extending the schema. Only the selected calculation can read the order.
var definitions = 0;
var reads = 0;
var summary = StructureSchema.Define("summary", (StructureBuilder<Order> b) =>
{
    definitions++;
    return (Count: b.Scalar("Count", o => o.Lines.Length),
        Cost: b.Scalar("Cost", o => { reads++; return o.Lines.Sum(l => l.UnitPrice * l.Quantity); }));
}, out var fields);
var extended = summary.Extend(b =>
{
    definitions++;
    return b.Scalar("Quantity", o => o.Lines.Sum(l => l.Quantity));
}, out var quantity);
if (definitions != 2 || summary.GetFields().Count() != 2 || reads != 0 ||
    extended.Select(fields.Count, quantity).Read(before).Values.Select(v => v.Value).ToArray() is not [2, 3] ||
    reads != 0 || extended.Select(fields.Cost).Read(before).Values.Single().Value is not 220m ||
    reads != 1 || definitions != 2)
    throw new InvalidOperationException("The builder or an unselected field ran unexpectedly.");

TypedViews.Check();
UseCase.Verified(15);
ViewComparisons.Check();
PriceRecovery.Check();
SupplierPrice.Check();
TypeRules.Check();
StatefulPrices.Check();

[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);
public sealed record Line([property: StructureSchemaKey] int Id, int Quantity, decimal UnitPrice);
[GenerateStructureSchema("pricing")]
public sealed class Pricing(Line line)
{
    public decimal Subtotal => line.Quantity * line.UnitPrice;
    public decimal Total => Subtotal * 1.1m;
}
