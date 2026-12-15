using System.Runtime.CompilerServices;
using Immutive.StructuralView;
using Amount = Immutive.StructuralView.StructureCalculationInput<Line, decimal>;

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
        }, Input(width), Input(height), Input(height));
    var diagonal = withDiagonal.GetField<double>("Diagonal");
    var final = withDiagonal.WithCalculation("Allowance", new(calculationId: "allowance/v1"), values =>
    {
        Interlocked.Increment(ref derivedCalls);
        return values[0] + values[1];
    }, Input(diagonal), Input(width));
    var allowance = final.GetField<double>("Allowance");
    // 依存する項目があれば定義の変更時に失敗し、元の計算と選択は有効なまま残る。
    Reject<ArgumentException>(() => final.Without(width));
    Reject<ArgumentException>(() => final.Without(diagonal));
    var trimmed = final.Without(allowance).Without(diagonal).Without(width);
    Check(trimmed.GetFields().Single().MemberId == "Height");
    Reject<ArgumentException>(() => trimmed.WithCalculation("Width", new(calculationId: "copy"), v => v[0], Input(height)));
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
    // 同じ入力を使い回しても、別の評価では取得し直す。
    Values(final.Select(width).Read(before), 3);
    Check(before.Reads == 3 && calls == 2 && derivedCalls == 2);
    Values(final.Select(allowance).Read(before), 8);
    Check(before.Reads == 5 && calls == 3 && derivedCalls == 3);
    Check(schema.GetFields().Count() == 2);
    Reject<InvalidOperationException>(() => projected.WithCalculation("New", new(calculationId: "v1"), v => v[0], Input(width)));
    Reject<ArgumentException>(() => final.WithCalculation("New", new(calculationId: "v1"), v => v[0],
        Input(StructureSchema.From<Parcel>("parcel").GetField<double>("Width"))));
    Reject<ArgumentOutOfRangeException>(() => final.WithCalculation("New", new(calculationId: "v1"), v => v[0],
        Enumerable.Repeat(Input(width), 33).ToArray()));
    CheckRows(final, keyed: true);
    CheckRows(final, keyed: false);
    CheckFailures(schema);
}

var literal = generated.WithCalculation<double>("Default", new(calculationId: "constant"), _ => 7d);
var constantInput = new Parcel(3, 4);
Values(literal.Select(literal.GetField<double>("Default")).Read(constantInput), 7);
Check(constantInput.Reads == 0);
Reject<ArgumentException>(() => generated.WithCalculation<double>("Wrong", new(), _ => 7d));

// 入力と計算を同じロックで扱える境界を検証する。
var wide = generated.Extend(b =>
{
    for (int i = 0; i < 61; i++) b.Scalar($"Item{i}", p => p.Width);
});
var limit = wide.WithCalculation("Copy", new(calculationId: "copy"), v => v[0], Input(Parcel.StructureFields.Width));
Values(limit.Select(limit.GetField<double>("Copy")).Read(new(3, 4)), 3);
Reject<NotSupportedException>(() => limit.Extend(b => b.Scalar("More", p => p.Height)));

foreach (var line in new[] { Line.StructureSchema, StructureSchema.From<Line>("line"),
    StructureSchema.Define<Line>("line", b =>
    {
        b.Scalar("Quantity", x => x.Quantity);
        b.Scalar("UnitPrice", x => x.UnitPrice);
        b.Scalar("Discount", x => x.Discount);
    }) })
    CheckMixedInputs(line);

Console.WriteLine("PASS CalculationContracts");

static StructureCalculationInput<Parcel, double> Input(StructureField<Parcel, double> field)
    => StructureCalculationInput<Parcel, double>.From(field, static x => x);

static void CheckMixedInputs(StructureSchema<Line> schema)
{
    int conversions = 0, totals = 0;
    var missing = new InvalidOperationException("Missing price");
    var quantity = schema.GetField<int>("Quantity");
    var price = schema.GetField<decimal?>("UnitPrice");
    var discount = schema.GetField<int?>("Discount");
    StructureSchema<Line> AddTotal(StructureSchema<Line> item)
        => item.WithCalculation("Total", new("USD", "line-total/v1"), v =>
        {
            Interlocked.Increment(ref totals);
            return v[0] * v[1] - v[2];
        }, Amount.From(price, p =>
        {
            Interlocked.Increment(ref conversions);
            return p ?? throw missing;
        }), Amount.From(quantity, static q => q), Amount.From(discount, static d => d ?? 0));

    var calculated = AddTotal(schema);
    var total = calculated.GetField<decimal>("Total");
    // 計算項目に必須の規則 ID を外せない。通常の単一値では従来どおり任意。
    Reject<ArgumentException>(() => calculated.WithContract(total, new(unitId: "USD")));
    var annotated = calculated.WithContract(total, new("USD", "line-total/v1", meaningId: "net"));
    Check(annotated.GetField<decimal>("Total").Info.Contract is { CalculationId: "line-total/v1", MeaningId: "net" });
    var plain = schema.WithContract(price, new(calculationId: "source/v1")).WithContract(price, new(unitId: "USD"));
    Check(plain.GetField<decimal?>("UnitPrice").Info.Contract is { UnitId: "USD", CalculationId: null });
    var grouped = StructureSchema.Define<Order>("order", b => b.Group("First", o => o.Lines[0], annotated));
    var nested = grouped.GetField<decimal>("First", "Total");
    Reject<ArgumentException>(() => grouped.WithContract(nested, new(unitId: "USD")));

    var input = new Line(3, 2.55m, 1);
    var single = calculated.Select(total, quantity).Read(input);
    Check(input.Reads == 0 && conversions == 0 && totals == 0);
    Parallel.For(0, 12, _ => Check(single.Values.Select(v => v.Value).SequenceEqual([6.65m, 3])));
    Check(input.Reads == 3 && conversions == 1 && totals == 1);

    // 変換とキー指定の順によらず、照合時に取得した数量を計算に再利用する。
    var orders = StructureSchema.Define<Order>("order", b => b.Repeat("Lines", o => o.Lines, schema));
    var rows = orders.GetRepeat<Line>("Lines");
    var first = orders.Transform(rows, AddTotal).WithKey(rows, quantity);
    var second = orders.WithKey(rows, quantity).Transform(rows, AddTotal);
    var saved = first.Select(first.GetRepeat(rows).All().Get(first.GetRepeat(rows).Element.GetField<decimal>("Total")))
        .SaveSelection();
    var before = new Order(Enumerable.Range(1, 65).Select(i => new Line(i, 2m, null)).ToArray());
    var after = new Order(Enumerable.Range(1, 65).Select(i => new Line(i, 2m, i == 65 ? 1 : null)).ToArray());
    var comparison = second.RestoreSelection(saved).Compare(before, after);
    Parallel.For(0, 12, i =>
    {
        if (i % 2 == 0) Check(comparison.Changes.Single() is { Before.Value: 130m, After.Value: 129m });
        else Check(comparison.After.Values.Count() == 65);
    });
    // 同じ比較の表示ツリーを作り直しても、計算と変換を繰り返さない。
    var style = new StructureStyle { NumberFormat = "F2", Culture = System.Globalization.CultureInfo.InvariantCulture };
    foreach (var display in new[] { comparison.ForDisplay(style), comparison.ForDisplay(style) })
    {
        var last = display.After.Values.Single();
        Check(last.Text == "129.00" && display.GetCounterpart(last)?.Text == "130.00");
        Check(last.GetSourcePath() is [_, { Key: 65 }, { MemberId: "Total" }]);
    }
    Check(before.Lines.Concat(after.Lines).All(x => x.Reads == 3));
    Check(conversions == 131 && totals == 131);
    Reject<ArgumentException>(() => second.Transform(rows, item => item.Without(price)));
    Reject<ArgumentException>(() => second.Transform(rows, item =>
        item.WithContract(item.GetField<decimal>("Total"), new(unitId: "USD"))));

    // 変換処理が欠損で失敗した場合も、計算結果と同じ単位で例外を共有する。
    foreach (bool repeated in new[] { false, true })
    {
        var absent = new Line(4, null, null);
        var attempts = conversions;
        var failed = repeated
            ? second.RestoreSelection(saved).Read(new([absent]))
            : calculated.Select(total).Read(absent);
        Parallel.For(0, 12, i =>
        {
            try { _ = failed.Values.Single(); }
            catch (InvalidOperationException ex) when (ReferenceEquals(ex, missing)) { return; }
            throw new InvalidOperationException("Expected the conversion error.");
        });
        Check(absent.Reads == (repeated ? 2 : 1) && conversions == attempts + 1 && totals == 131);
    }
}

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
        }, Input(schema.GetField<double>("Width")));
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
internal sealed record Order(Line[] Lines);

[GenerateStructureSchema("line")]
internal sealed class Line(int quantity, decimal? price, int? discount)
{
    internal int Reads;
    public int Quantity { get { Interlocked.Increment(ref Reads); return quantity; } }
    public decimal? UnitPrice { get { Interlocked.Increment(ref Reads); return price; } }
    public int? Discount { get { Interlocked.Increment(ref Reads); return discount; } }
}

internal struct Tally : IStructureValueVisitor, IStructureChangeVisitor
{
    public int Values, Changes;
    public bool Value<T>(in StructureVisitPath path, T value) { Values++; return true; }
    public bool Modified<T>(in StructureVisitPath path, T before, T after) { Changes++; return true; }
    public bool Structural(StructureChange change) => throw new Exception("Unexpected structural change.");
}
