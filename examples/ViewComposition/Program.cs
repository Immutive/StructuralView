using System.Globalization;
using Immutive.StructuralView;
using OrderExample;

var before = OrderCase.Before();
var after = OrderCase.After();
var unitPrice = Order.StructureFields.Lines.ByKey(7).UnitPrice;
var schema = Order.StructureSchema.Select(unitPrice);
var comparison = schema.Compare(before, after);
if (comparison.Before.Values.Single().Value is not 100m || comparison.After.Values.Single().Value is not 50m ||
    comparison.Changes.Single().Path[^2].Key is not 7 || schema.Read(after).Values.Single().Value is not 50m)
    throw new InvalidOperationException("明細 7 の単価を確認できません。");

// Both schemas use the key declared on Line.Id and add tax at run time.
// どちらのスキーマも Line.Id の [StructureSchemaKey] を使う。税額は実行時に追加する。
var generated = Order.StructureSchema;
var items = Order.StructureFields.Lines;
var generatedSelection = WithTax(generated, items.Source, items.UnitPrice);
var reflected = StructureSchema.From<Order>("orders");
var lines = reflected.GetRepeat<Line>(nameof(Order.Lines));
var reflectedSelection = WithTax(reflected, lines, lines.Element.GetField<decimal>(nameof(Line.UnitPrice)));

Check("生成 + Extend", generatedSelection.Compare(before, after));
Check("Reflection + Extend", reflectedSelection.Compare(before, after));

// The quote shows tax per unit and omits the line subtotal.
// 見積書では明細の小計を使わず、1 個あたりの税額を表示する。
var quote = Order.StructureSchema.Transform(items, line => line
    .Without(items.Subtotal)
    .Extend(b => b.Scalar("Tax", x => x.UnitPrice / 10)));
var quoteLines = quote.GetRepeat(items.Source);
var tax = quoteLines.Element.GetField<decimal>("Tax");
var tax8 = quote.Select(quoteLines.ByKey(8).Get(tax));
var saved = tax8.SaveSelection();
var revised = quote.RestoreSelection(saved).Compare(before, after);
var difference = revised.Changes.Single();
if (difference is not { Before.Value: 2.5m, After.Value: 4m })
    throw new InvalidOperationException("明細 8 の税額を確認できません。");
Console.WriteLine($"見積書  明細 8 の 1 個あたりの税額 {difference.Before.Value} → {difference.After.Value}");

// Reflection matches these unannotated elements by position even though they have an Id.
// 属性のない型を Reflection で読むと、Id という項目があっても位置で照合する。
var plainBefore = new PlainOrder([new(7, 100m, 1), new(8, 25m, 1)]);
var plainAfter = new PlainOrder([new(8, 40m, 1), new(7, 50m, 2)]);
var positional = StructureSchema.From<PlainOrder>("positional-orders");
var rows = positional.GetRepeat<PlainLine>(nameof(PlainOrder.Lines));
var id = rows.Element.GetField<int>(nameof(PlainLine.Id));
var keyed = positional.WithKey(rows, id, policyId: "order-line-id");
var line7 = keyed.GetRepeat(rows).ByKey(7);
var unit = keyed.Select(line7.Get(rows.Element.GetField<decimal>(nameof(PlainLine.UnitPrice))));
var replay = keyed.RestoreSelection(unit.SaveSelection());
if (replay.Compare(plainBefore, plainAfter).Changes.Single() is not { Before.Value: 100m, After.Value: 50m })
    throw new InvalidOperationException("明細 7 の単価の変更を確認できません。");
var first = positional.Select(rows.ByIndex(0).Get(rows.Element.GetField<int>(nameof(PlainLine.Id))));
var change = first.Compare(plainBefore, plainAfter).Changes.Single();
if (change.Before?.Value is not 7 || change.After?.Value is not 8)
    throw new InvalidOperationException("先頭の明細は 7 から 8 に変わります。");
Console.WriteLine($"属性なし + Reflection  先頭の明細 {change.Before.Value} → {change.After.Value}");

// Use the public line members as they are. Supply the tax calculation and a key for the parent.
// 明細の公開項目をそのまま使い、税額の計算と、親で使うキーだけを指定する。
var reflectedLine = StructureSchema.From<PlainLine>("line").Extend(b => b.Scalar("Tax", Tax));
var plainComparison = SelectById(reflectedLine).Compare(plainBefore, plainAfter);
Check("属性なし + Reflection + Define", plainComparison);

// Render one comparison in two languages using the same order type and matching rules.
// 注文の型や照合規則に触れず、同じ比較を二つの言語で表示する。
var price = new StructureItemStyle
{
    Label = culture => culture.TwoLetterISOLanguageName == "ja" ? "単価" : "Unit price"
}.WithFormat<decimal>((value, culture) => value.ToString("N2", culture));
var style = new StructureStyle { Culture = CultureInfo.GetCultureInfo("en-US") }
    .WithMember<PlainLine>(nameof(PlainLine.UnitPrice), price);
var japanese = plainComparison.RenderMarkdown(style with { UICulture = CultureInfo.GetCultureInfo("ja-JP") });
var english = plainComparison.RenderMarkdown(style with { UICulture = CultureInfo.GetCultureInfo("en-US") });
if (!japanese.Contains("単価") || !english.Contains("Unit price") ||
    !japanese.Contains("50.00") || !english.Contains("50.00") || plainComparison.Changes.Count() != 1)
    throw new InvalidOperationException("単価の表示と差分件数が一致しません。");

// A manual definition can expose just the unit price and tax.
// 明細の項目も自分で定義する場合は、必要な単価と税額だけを登録できる。
var manualLine = StructureSchema.Define<PlainLine>("line", b =>
{
    b.Scalar(nameof(PlainLine.UnitPrice), line => line.UnitPrice);
    b.Scalar("Tax", Tax);
});
Check("属性なし + Define", SelectById(manualLine).Compare(plainBefore, plainAfter));

// Count price lookups. Reading only the quantity should leave the count at zero.
// 価格表の参照をカウンターで再現する。数量だけを読むときは単価が要らない。
int lookups = 0;
decimal Lookup(Line line)
{
    lookups++;
    return line.UnitPrice;
}

var amounts = PricedLine.Define();
var prices = amounts.MapSource<Line>(line => new PricedLine(line, Lookup));
var quantity = prices.GetField<int>("Quantity");
var input = new Line(7, 100m, 2);
if (prices.Select(quantity).Read(input).Values.Single().Value is not 2 || lookups != 0)
    throw new InvalidOperationException("数量の取得で価格表を参照しました。");
var priced = prices.Read(input);
var values = priced.Values.ToDictionary(v => v.Path[0].MemberId!, v => v.Value);
_ = priced.ForDisplay(new());
if (values["UnitPrice"] is not 100m || values["Total"] is not 200m || values["Tax"] is not 20m || lookups != 1)
    throw new InvalidOperationException("単価・金額・税額で価格表の参照を共有できません。");
Console.WriteLine($"単価 {values["UnitPrice"]}、金額 {values["Total"]}、税額 {values["Tax"]}、価格表の参照 {lookups} 回");

static decimal Tax(PlainLine line) => line.UnitPrice * line.Quantity * 0.10m;

static StructureSchema<PlainOrder> SelectById(StructureSchema<PlainLine> item)
{
    var schema = StructureSchema.Define<PlainOrder>("plain-orders", b =>
        b.Repeat(nameof(PlainOrder.Lines), order => order.Lines, line => line.Id, item));
    var row = schema.GetRepeat<PlainLine>(nameof(PlainOrder.Lines)).ByKey(7);
    return schema.Select(row.Get(item.GetField<decimal>(nameof(PlainLine.UnitPrice))),
        row.Get(item.GetField<decimal>("Tax")));
}

static StructureSchema<Order> WithTax(StructureSchema<Order> source, StructureRepeat<Order, Line> lines,
    StructureField<Line, decimal> unitPrice)
{
    var row = lines.ByKey(7);
    var price = row.Get(unitPrice);
    var extended = source.Extend(lines, "tax", b =>
        b.Scalar("Tax", line => line.Subtotal * 0.10m), out var tax);

    if (source.GetDescendants().Any(field => field.MemberId == "Tax") ||
        !extended.GetDescendants().Any(field => field.MemberId == "Tax"))
        throw new InvalidOperationException("拡張したスキーマだけに税額が必要です。");
    return extended.Select(price, row.Get(tax));
}

static void Check(string name, StructureComparison comparison)
{
    var before = comparison.Before.Values.Select(value => value.Value).ToArray();
    var after = comparison.After.Values.Select(value => value.Value).ToArray();
    var change = comparison.Changes.Single();
    if (!before.SequenceEqual([100m, 10m]) || !after.SequenceEqual([50m, 10m]) ||
        change.Path[^2].Key is not 7 || change.Path[^1].MemberId != nameof(Line.UnitPrice))
        throw new InvalidOperationException($"{name} で明細 7 の単価と税額が期待値と異なります。");
    Console.WriteLine($"{name}  明細 7 の単価 {before[0]} → {after[0]}、税額 {before[1]} → {after[1]}");
}

sealed record PlainOrder(IReadOnlyList<PlainLine> Lines);
sealed record PlainLine(int Id, decimal UnitPrice, int Quantity);
