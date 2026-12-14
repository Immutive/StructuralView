using Immutive.StructuralView;

var before = new Order([new(7, "Pen", 100, 2), new(8, "Box", 300, 3)]);
var after = new Order([new(8, "Box", 400, 3), new(7, "Ink", 100, 4)]);
List<int> calculated = [];
int Subtotal(Line line)
{
    calculated.Add(line.Id);
    return line.Price * line.Quantity;
}

StructureField<Line, int> price = null!;
StructureField<Line, string> name = null!;
var item = StructureSchema.Define<Line>("line", b =>
{
    price = b.Scalar("Price", x => x.Price);
    name = b.Scalar("Name", x => x.Name);
    b.Scalar<int>("Cost", _ => throw new Exception("Unselected cost was read"));
});
StructureRepeat<Order, Line> lines = null!;
var orders = StructureSchema.Define<Order>("orders", b =>
{
    lines = b.Repeat("Lines", x => x.Lines, x => x.Id, item, policyId: "line-id");
    b.Scalar<string>("Notes", _ => throw new Exception("Unselected notes were read"));
});
var seven = lines.ByKey(7);
var pens = lines.Where(name, value => value == "Pen");

// 現行。選択後も定義の全項目が見え、追加と再選択は実行時に拒否される。
var current = orders.Select(seven.Get(price));
Check(current.IsSelected && current.GetFields().Any(f => f.MemberId == "Notes"));
Check(current.GetDescendants().Any(f => f.MemberId == "Cost"));
Check(orders.ExportStructure(TypeId).Compare(current.ExportStructure(TypeId)).Count == 0);
Reject<InvalidOperationException>(() => current.Extend(lines, "pricing", b => b.Scalar("Subtotal", Subtotal)));
Reject<InvalidOperationException>(() => current.Select(pens.Get(price)));
var saved = current.SaveSelection();
Reject<InvalidOperationException>(() => current.RestoreSelection(saved));
var reselected = orders.Select(lines.ByKey(8).Get(price));
Values(reselected.Read(before), 300);
Values(current.Read(before), 100);
Console.WriteLine("Current: unselected fields visible, same definition, further composition rejected.");

// 案 A。定義と実行を分けて、項目追加後に読みたい範囲を明示する。
StructureField<Line, int> subtotal = null!;
var priced = orders.Extend(lines, "pricing", b => subtotal = b.Scalar("Subtotal", Subtotal));
var quote = Selected<Order>.Create(priced, seven.Get(price), seven.Get(subtotal));
Check(calculated.Count == 0);
Values(quote.Read(before), 100, 200);
Calculations(7);
SingleChange(quote.Compare(before, after));
Calculations(7, 7);
Values(Selected<Order>.Restore(priced, saved).Read(before), 100);
Calculations();
Values(Selected<Order>.Restore(priced, quote.SaveSelection()).Read(after), 100, 400);
Calculations(7);
Reject<ArgumentException>(() => Selected<Order>.Restore(orders, quote.SaveSelection()));
Console.WriteLine("Define first: 7 => [100, 200], subtotal 200 -> 400, saved scope restored.");

// 入れ子の定義では全注文に小計を定義し、実行時だけ注文と明細を絞る。
StructureRepeat<Batch, Order> all = null!;
var batches = StructureSchema.Define<Batch>("batch", b => all = b.Repeat("Orders", x => x.Orders, orders));
StructureField<Line, int> amount = null!;
var invoiced = batches.Extend(all.All().Repeat(lines), "pricing", b => amount = b.Scalar("Subtotal", Subtotal));
var second = all.ByIndex(1).Repeat(lines).ByKey(7);
var nested = Selected<Batch>.Create(invoiced, second.Get(price), second.Get(amount));
var batchBefore = new Batch([after, before]);
var batchAfter = new Batch([before, after]);
var restored = Selected<Batch>.Restore(invoiced, nested.SaveSelection());
Calculations();
Values(restored.Read(batchBefore), 100, 200);
Calculations(7);
SingleChange(restored.Compare(batchBefore, batchAfter));
Calculations(7, 7);
Console.WriteLine("Nested: order index 1, key 7, subtotal 200 -> 400 after restore.");

// 同じ繰り返しでも項目ごとに異なる範囲があり得る。全体に共通の条件を推測できない。
var mixed = priced.Select(seven.Get(price), lines.ByKey(8).Get(subtotal));
Values(mixed.Read(before), 100, 900);
Calculations(8);

// 誤った実装例。追加項目だけ All() にすると選択外の明細 8 の小計まで読む。
foreach (var scope in new[] { seven, pens })
{
    var widened = priced.Select(scope.Get(price), lines.All().Get(subtotal));
    Values(widened.Read(before), 100, 200, 900);
    Calculations(7, 8);
}
Console.WriteLine("Implicit All: both ByKey and Where also read 8 => 900.");

// 案 B。明細の選択条件を一つ保持し、追加項目にも明示済みの範囲を使う。
var pick = LineSelection.Create(orders, lines, seven, price);
var expanded = pick.Extend("pricing", "Subtotal", Subtotal);
Check(calculated.Count == 0);
Values(pick.Selected.Read(before), 100);
Calculations();
Values(expanded.Selected.Read(before), 100, 200);
Calculations(7);
Check(priced.ExportStructure(TypeId).Compare(expanded.Definition.ExportStructure(TypeId)).Count == 0);
Check(!orders.GetDescendants().Any(f => f.MemberId == "Subtotal"));
Values(Selected<Order>.Restore(priced, expanded.Selected.SaveSelection()).Read(after), 100, 400);
Calculations(7);
SingleChange(expanded.Selected.Compare(before, after));
Calculations(7, 7);
var filtered = LineSelection.Create(orders, lines, pens, price).Extend("pricing", "Subtotal", Subtotal);
Values(filtered.Selected.Read(before), 100, 200);
Calculations(7);
Values(filtered.Selected.Read(after));
Calculations();
SingleChange(filtered.Selected.Compare(before, after));
Calculations(7, 7);
Reject<NotSupportedException>(() => filtered.Selected.SaveSelection());
Console.WriteLine("Select first: only 7, even across Pen -> Ink. Predicate cannot be saved.");

void Calculations(params int[] expected)
{
    Check(calculated.SequenceEqual(expected));
    calculated.Clear();
}
static void Values(StructureTree tree, params int[] expected)
    => Check(tree.Values.Select(v => (int)v.Value!).SequenceEqual(expected));
static void SingleChange(StructureComparison comparison)
{
    var change = comparison.Changes.Single();
    Check(change.Before!.Value is 200 && change.After!.Value is 400);
}
static string TypeId(Type type) => type.FullName ?? type.Name;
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

sealed record Batch(IReadOnlyList<Order> Orders);
sealed record Order(IReadOnlyList<Line> Lines);
sealed record Line(int Id, string Name, int Price, int Quantity);

sealed class Selected<T>
{
    private readonly StructureSchema<T> execution;
    private Selected(StructureSchema<T> execution) => this.execution = execution;
    public static Selected<T> Create(StructureSchema<T> definition, params StructureSelection<T>[] fields)
        => new(definition.Select(fields));
    public static Selected<T> Restore(StructureSchema<T> definition, string saved)
        => new(definition.RestoreSelection(saved));
    public StructureTree Read(T input) => execution.Read(input);
    public StructureComparison Compare(T before, T after) => execution.Compare(before, after);
    public string SaveSelection() => execution.SaveSelection();
}

// 注文の明細一箇所だけを扱う。保存した選択から条件を推測しない。
sealed class LineSelection
{
    private readonly StructureRepeat<Order, Line> lines;
    private readonly StructureElementSelection<Order, Line> scope;
    private readonly StructureSelection<Order>[] fields;
    public StructureSchema<Order> Definition { get; }
    public Selected<Order> Selected { get; }

    private LineSelection(StructureSchema<Order> definition, StructureRepeat<Order, Line> lines,
        StructureElementSelection<Order, Line> scope, StructureSelection<Order>[] fields)
    {
        (Definition, this.lines, this.scope, this.fields) = (definition, lines, scope, fields);
        Selected = Selected<Order>.Create(definition, fields);
    }

    public static LineSelection Create<T>(StructureSchema<Order> definition, StructureRepeat<Order, Line> lines,
        StructureElementSelection<Order, Line> scope, StructureField<Line, T> field)
        => new(definition, lines, scope, [scope.Get(field)]);

    public LineSelection Extend<T>(string additionId, string memberId, Func<Line, T> read)
    {
        StructureField<Line, T> added = null!;
        var next = Definition.Extend(lines, additionId, b => added = b.Scalar(memberId, read));
        return new(next, lines, scope, [.. fields, scope.Get(added)]);
    }
}
