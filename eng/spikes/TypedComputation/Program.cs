using System.Runtime.CompilerServices;
using Immutive.StructuralView;

var generated = Parcel.StructureSchema;
var reflected = StructureSchema.From<Parcel>("parcel");
var manual = StructureSchema.Define<Parcel>("parcel", b =>
{
    b.Scalar("Width", p => p.Width);
    b.Scalar("Height", p => p.Height);
});
string? saved = null;
foreach (var schema in new[] { generated, reflected, manual })
{
    int calls = 0, derivedCalls = 0;
    var width = schema.GetField<double>("Width");
    var height = schema.GetField<double>("Height");
    var withDiagonal = schema.WithCalculation("Diagonal", new("cm", "diagonal/v1"),
        values =>
        {
            Interlocked.Increment(ref calls);
            return Math.Sqrt(values[0] * values[0] + values[1] * values[2]);
        }, width, height, height);
    var diagonal = withDiagonal.GetField<double>("Diagonal");
    var final = withDiagonal.WithCalculation("Allowance", new(calculationId: "allowance/v1"), values =>
    {
        Interlocked.Increment(ref derivedCalls);
        return values[0] + values[1];
    }, diagonal, width);
    var allowance = final.GetField<double>("Allowance");
    // 依存する項目があれば定義の変更時に失敗し、元の計算と選択は有効なまま残る。
    Reject<ArgumentException>(() => final.Without(width));
    Reject<ArgumentException>(() => final.Without(diagonal));
    var trimmed = final.Without(allowance).Without(diagonal).Without(width);
    Check(trimmed.GetFields().Single().MemberId == "Height");
    Reject<ArgumentException>(() => trimmed.WithCalculation("Width", new(calculationId: "copy"), v => v[0], height));
    Check(calls == 0 && derivedCalls == 0);
    Check(diagonal.Info.Contract is { UnitId: "cm", CalculationId: "diagonal/v1" });
    saved ??= final.Select(allowance, diagonal, width).SaveSelection();
    var projected = final.RestoreSelection(saved);
    var before = new Parcel(3, 4);
    var after = new Parcel(6, 8);
    var comparison = projected.Compare(before, after);
    Check(calls == 0 && derivedCalls == 0 && before.Reads == 0 && after.Reads == 0);
    Parallel.For(0, 12, i =>
    {
        if (i % 3 == 0) Check(comparison.Changes.Count() == 3);
        if (i % 3 == 1) Values(comparison.Before, 8, 5, 3);
        if (i % 3 == 2) Values(comparison.After, 16, 10, 6);
    });
    _ = comparison.RenderMarkdown();
    _ = comparison.RenderHtml();
    Check(calls == 2 && derivedCalls == 2 && before.Reads == 2 && after.Reads == 2);
    // A new result owns its own slots even with the same input instance.
    Values(final.Select(width).Read(before), 3);
    Check(before.Reads == 3 && calls == 2 && derivedCalls == 2);
    Values(final.Select(allowance).Read(before), 8);
    Check(before.Reads == 5 && calls == 3 && derivedCalls == 3);
    Check(schema.GetFields().Count() == 2);
    Reject<InvalidOperationException>(() => projected.WithCalculation("New", new(calculationId: "v1"), v => v[0], width));
    Reject<ArgumentException>(() => final.WithCalculation("New", new(calculationId: "v1"), v => v[0],
        StructureSchema.From<Parcel>("parcel").GetField<double>("Width")));
    Reject<ArgumentOutOfRangeException>(() => final.WithCalculation("New", new(calculationId: "v1"), v => v[0],
        Enumerable.Repeat(width, 33).ToArray()));
    CheckRows(final, keyed: true);
    CheckRows(final, keyed: false);
    CheckFailures(schema);
}

var literal = generated.WithCalculation<double>("Default", new(calculationId: "constant"), _ => 7d);
var constantInput = new Parcel(3, 4);
Values(literal.Select(literal.GetField<double>("Default")).Read(constantInput), 7);
Check(constantInput.Reads == 0);
Reject<ArgumentException>(() => generated.WithCalculation<double>("Wrong", new(), _ => 7d));

// Keep sibling dependency reads on the same memoization page.
var wide = generated.Extend(b =>
{
    for (int i = 0; i < 61; i++) b.Scalar($"Item{i}", p => p.Width);
});
var limit = wide.WithCalculation("Copy", new(calculationId: "copy"), v => v[0], Parcel.StructureFields.Width);
Values(limit.Select(limit.GetField<double>("Copy")).Read(new(3, 4)), 3);
Reject<NotSupportedException>(() => limit.Extend(b => b.Scalar("More", p => p.Height)));

var money = StructureSchema.Define<Line>("line", b =>
{
    b.Scalar("UnitPrice", x => x.UnitPrice);
    b.Scalar("Quantity", x => x.Quantity);
});
var orders = money.WithCalculation("Total", new(calculationId: "line-total/v1"), v => v[0] * v[1],
    money.GetField<decimal>("UnitPrice"), money.GetField<decimal>("Quantity"));
Check(orders.Select(orders.GetField<decimal>("Total")).Read(new(2.55m, 3m)).Values.Single().Value is 7.65m);
Timings.Run(args is ["--measure"]);
Console.WriteLine("PASS TypedComputation: shared scalar and column slots, independent results, errors, selection and visitors.");

static void CheckRows(StructureSchema<Parcel> schema, bool keyed)
{
    StructureRepeat<Shipment, Parcel> rows = null!;
    var shipments = StructureSchema.Define<Shipment>("shipping", b =>
    {
        rows = keyed
            ? b.Repeat("Items", p => p.Items, p => p.Id, schema)
            : b.Repeat("Items", p => p.Items, schema);
    });
    var diagonal = schema.GetField<double>("Diagonal");
    var allowance = schema.GetField<double>("Allowance");
    var width = schema.GetField<double>("Width");
    if (!keyed) Reject<NotSupportedException>(() => shipments.WithKey(rows, diagonal));
    Reject<ArgumentException>(() => shipments.Transform(rows, row => row.Without(diagonal)));
    var kept = shipments.Transform(rows, row => row.Without(allowance));
    var saved = shipments.Select(rows.All().Get(diagonal)).SaveSelection();
    var parcels = new Shipment([new(3, 4, 7), new(6, 8, 8)]);
    Values(kept.RestoreSelection(saved).Read(parcels), 5, 10);
    Check(parcels.Items.All(p => p.Reads == 2));
    var before = new Shipment([new(3, 4, 7), new(6, 8, 8)]);
    var after = new Shipment([new(6, 8, 7), new(6, 8, 8)]);
    var row = keyed ? rows.ByKey(7) : rows.ByIndex(0);
    var subset = shipments.Select(row.Get(allowance), row.Get(diagonal), row.Get(width));
    Values(subset.Read(before), 8, 5, 3);
    Check(before.Items[0].Reads == 2 && before.Items[1].Reads == 0);

    var all = rows.All();
    var selected = shipments.Select(all.Get(diagonal), all.Get(allowance), all.Get(width));
    foreach (var definition in new[] { shipments, selected })
    {
        int count = definition.IsSelected ? 3 : 4;
        int left = before.Items[0].Reads;
        int right = after.Items[0].Reads;
        var comparison = definition.Compare(before, after);
        Parallel.For(0, 12, i =>
        {
            if (i % 2 == 0) Check(comparison.Changes.Count() == count);
            else Check(comparison.After.Values.Count() == 2 * count);
        });
        Check(comparison.Changes.Single(x => x.Path[^1].MemberId == "Diagonal") is { Before.Value: 5d, After.Value: 10d });
        Check(before.Items[0].Reads == left + 2 && after.Items[0].Reads == right + 2);
    }

    var visitor = new Tally();
    int beforeVisits = before.Items[0].Reads;
    int afterVisits = after.Items[0].Reads;
    Check(shipments.VisitValues(before, ref visitor) && visitor.Values == 8);
    Check(shipments.VisitChanges(before, after, ref visitor) && visitor.Changes == 4);
    Check(before.Items[0].Reads == beforeVisits + 4 && after.Items[0].Reads == afterVisits + 2);
    if (keyed)
    {
        var sorted = shipments.Compare(before, new([after.Items[1], after.Items[0]]));
        Check(sorted.Changes.Count() == 5);
        Check(sorted.Changes.Single(x => x.Path[^1].MemberId == "Allowance").Path[^2].Key is 7);
    }
}

static void CheckFailures(StructureSchema<Parcel> schema)
{
    foreach (bool getterFails in new[] { false, true })
    {
        int attempts = 0;
        var failure = new ArithmeticException("Test error");
        var broken = schema.WithCalculation("Broken", new(calculationId: "fail"), v =>
        {
            Interlocked.Increment(ref attempts);
            throw failure;
        }, schema.GetField<double>("Width"));
        var field = broken.GetField<double>("Broken");
        var group = StructureSchema.Define<Shipment>("error", b => b.Repeat("Items", x => x.Items, broken));
        var rows = group.GetRepeat<Parcel>("Items");
        foreach (bool repeated in new[] { false, true })
        {
            attempts = 0;
            var input = new Parcel(3, 4, error: getterFails ? failure : null);
            var tree = repeated
                ? group.Select(rows.All().Get(field)).Read(new([input]))
                : broken.Select(field).Read(input);
            Parallel.For(0, 12, i =>
            {
                try { _ = tree.Values.Single(); }
                catch (ArithmeticException ex) when (ReferenceEquals(failure, ex)) { return; }
                throw new InvalidOperationException("Expected the original error.");
            });
            Check(input.Reads == 1 && attempts == (getterFails ? 0 : 1));
        }
    }
}

static void Values(StructureTree tree, params double[] expected)
    => Check(tree.Values.Select(v => (double)v.Value!).SequenceEqual(expected));

static void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? assertion = null)
{
    if (!ok) throw new InvalidOperationException(assertion);
}

static void Reject<T>(Action run) where T : Exception
{
    try { run(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}");
}

[GenerateStructureSchema("parcel")]
internal sealed class Parcel(double width, double height, int id = 0, Exception? error = null)
{
    [StructureSchemaIgnore] public int Reads;
    [StructureSchemaIgnore] public int Id => id;
    public double Width
    {
        get
        {
            Interlocked.Increment(ref Reads);
            if (error is not null) throw error;
            return width;
        }
    }
    public double Height { get { Interlocked.Increment(ref Reads); return height; } }
}

internal sealed record Shipment(Parcel[] Items);
internal sealed record Line(decimal UnitPrice, decimal Quantity);

internal struct Tally : IStructureValueVisitor, IStructureChangeVisitor
{
    public int Values, Changes;
    public bool Value<T>(in StructureVisitPath path, T value) { Values++; return true; }
    public bool Modified<T>(in StructureVisitPath path, T before, T after) { Changes++; return true; }
    public bool Structural(StructureChange change) => throw new Exception("Unexpected structural change.");
}
