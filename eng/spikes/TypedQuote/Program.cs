using Immutive.StructuralView;

var before = new Part(1, 1, [
    new Part(2, 2, [new Part(3, 3, []), new Part(4, 6, [])])
]);
var after = new Part(1, 1, [
    new Part(2, 2, [new Part(4, 6, []), new Part(3, 5, [])])
]);

// モデルに宣言した金額。部品の並びが変わっても同じ ID を追う。
var part3 = Part.StructureFields.Children.ByKey(2).Children.ByKey(3);
var selected = Part.StructureSchema.Select(part3.Cost);
var change = selected.Compare(before, after).Changes.Single();
Console.WriteLine($"部品 3 の金額　{change.Before!.Value} 円 → {change.After!.Value} 円");

// 見積もりごとに単価が変わる場合。元のモデルに新しいプロパティを足さずに計算する。
int unitPrice = 120;
var quote = Part.StructureSchema.ExtendAll(
    "quote", "QuotedCost", (Part p) => p.Quantity * unitPrice, out var quotedCost);
var revised = quote.Select(part3.Get(quotedCost));
var difference = revised.Compare(before, after).Changes.Single();
Console.WriteLine($"部品 3 の見積額　{difference.Before!.Value} 円 → {difference.After!.Value} 円");

[GenerateStructureSchema("parts")]
public sealed record Part(
    [property: StructureSchemaKey] int Id,
    int Quantity,
    Part[] Children)
{
    public int Cost => Quantity * 100;
}
