using Immutive.StructuralView;

// 部品 1 の子は 2、その子は 3 と 4。
// 改訂時に 3 と 4 の順番が入れ替わり、3 の数量が変わった。
var before = new Part(1, 1, [
    new Part(2, 2, [new Part(3, 3, []), new Part(4, 6, [])])
]);
var after = new Part(1, 1, [
    new Part(2, 2, [new Part(4, 6, []), new Part(3, 5, [])])
]);

// 子も同じ部品定義で読み、並び順に関係なく ID で照合する。
var parts = StructureSchema.Define<Part>("parts", b =>
{
    b.Scalar("Quantity", p => p.Quantity);
    b.RepeatSelf("Children", p => p.Children, p => p.Id);
});

// どの部品にも、数量 × 100 円で求める金額を追加する。
var quote = parts.ExtendAll("quote", "Cost",
    (Part p) => p.Quantity * 100, out var cost);

// 部品 1 → 2 → 3 とたどり、部品 3 の金額だけを選ぶ。
var children = parts.GetRepeat<Part>("Children");
var grandchildren = children.Element.GetRepeat<Part>("Children");
var part3 = children.ByKey(2).Repeat(grandchildren).ByKey(3);
var selected = quote.Select(part3.Get(cost));

var change = selected.Compare(before, after).Changes.Single();
Console.WriteLine($"部品 3 の金額　{change.Before!.Value} 円 → {change.After!.Value} 円");

record Part(int Id, int Quantity, Part[] Children);
