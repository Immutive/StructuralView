using System.Globalization;
using System.Text.Json.Nodes;
using Immutive.StructuralView;

var fields = Order.StructureFields;
var generated = Order.StructureView;
var byId = generated.WithKey(fields.Lines.Source, fields.Lines.Id, policyId: "line-id");
var lines = byId.Repeat(fields.Lines.Source);
var chosen = byId.Select(fields.Shipping, lines.ByKey(7).Get(fields.Lines.Price));
var before = new Order([new(7, 100), new(8, 20)], 500);
var after = new Order([new(8, 20), new(7, 50)], 500);
Assert(chosen.Compare(before, after).Changes.Single().After!.Value is 50, "price by ID");
var saved = chosen.SaveSelection();

var reflected = StructureView.From<Order>("orders");
Check("generated", generated, fields.Lines.Source, saved);
Check("reflection", reflected, reflected.Repeat<Line>("Lines"), saved);
CheckPolicyChange();
var cartSelection = OrderDisplay.Run(Cart.StructureView, Cart.StructureFields.Lines.Source);
var reflectedCart = StructureView.From<Cart>("cart");
OrderDisplay.Run(reflectedCart, reflectedCart.Repeat<CartLine>("Lines"), cartSelection);
if (args.Contains("--measure"))
{
    Measure("Generated", byId);
    var reflectedRows = reflected.Repeat<Line>("Lines");
    Measure("Reflection", reflected.WithKey(reflectedRows, reflectedRows.Element.Field<int>("Id"), policyId: "line-id"));
    Func<Line, int> key = line => line.Id;
    var item = StructureView.Define<Line>("line", b =>
    {
        b.Scalar("Id", key);
        b.Scalar("Price", line => line.Price);
    });
    var manual = StructureView.Define<Order>("orders", b =>
    {
        b.Repeat("Lines", o => o.Lines, key, item, policyId: "line-id");
        b.Scalar("Shipping", o => o.Shipping);
    });
    Measure("Manual", manual);
}

void Check(string route, StructureView<Order> source, StructureRepeat<Order, Line> rows, string json)
{
    Line.Reset();
    var id = rows.Element.Field<int>("Id");
    var price = rows.Element.Field<int>("Price");
    var first = rows.ByIndex(0).Get(price);
    var indexed = source.Select(first);
    var keyed = source.WithKey(rows, id, policyId: "line-id");
    var keyedRows = keyed.Repeat(rows);
    var restored = keyed.RestoreSelection(json);
    Assert(keyed.GetFields().Single(f => f.MemberId == "Lines").KeyType == typeof(int), "keyed");
    Assert(source.GetFields().Single(f => f.MemberId == "Lines").KeyType is null, "original unchanged");
    Assert(keyed.GetFields().All(f => f.MemberId != "Secret"), "ignored member");
    Assert(Snapshot(keyed).Compare(Snapshot(byId)).Count == 0, "same definition");
    Reject<ArgumentException>(() => source.RestoreSelection(json));
    Reject<ArgumentException>(() => keyed.RestoreSelection(indexed.SaveSelection()));
    Reject<ArgumentException>(() => keyed.Select(first));
    Reject<ArgumentException>(() => keyedRows.ByIndex(0));
    Reject<ArgumentException>(() => keyedRows.ByKey("7"));
    Reject<ArgumentException>(() => keyed.WithKey(keyedRows, id));
    Reject<InvalidOperationException>(() => indexed.WithKey(rows, id));
    Reject<ArgumentException>(() => source.WithKey(rows, StructureView.From<Line>("other").Field<int>("Id")));
    Assert(Line.Counts == (0, 0), "definition and restore must not touch input");
    Assert(indexed.Read(after).Values.Single().Value is 20, "old view still positional");
    Assert(restored.Read(after).Values.Select(v => (int)v.Value!).SequenceEqual([500, 50]), "restored selection");

    Line.Reset();
    var full = keyed.Compare(before, after);
    var changes = full.Changes.ToList();
    Assert(changes.Count == 2 && changes.Single(c => c.Kind == StructureChangeKind.Modified).Path[^2].Key is 7
        && changes.Single(c => c.Kind == StructureChangeKind.Reordered).BeforeOrder.Count == 2, "alignment");
    var visible = full.RenderMarkdown(new() { UICulture = CultureInfo.GetCultureInfo("en-US") });
    var hidden = full.RenderHtml(new() { HiddenPaths = [changes.Single(c => c.Kind == StructureChangeKind.Modified).Path] });
    Assert(visible.Contains("Price") && !hidden.Contains("Price") && full.Changes.Count() == 2, "display only");
    Assert(Line.Counts == (4, 4), "one read per row for comparison + output");
    var reads = Line.Counts;

    Line.Reset();
    var row = keyedRows.ByKey(7);
    var extended = keyed.Extend(keyedRows, "extra", b => b.Scalar("Tax", l => l.BasePrice / 10));
    var extendedRows = extended.Repeat(rows);
    var tax = extendedRows.Element.Field<int>("Tax");
    var view = extended.Select(row.Get(price), row.Get(id), row.Get(tax));
    var result = view.Compare(before, after);
    Assert(result.After.Values.Select(v => (int)v.Value!).SequenceEqual([50, 7, 5]), "extend + select");
    Assert(result.Changes.Count() == 2, "same row changed fields");
    Assert(Line.Counts == (4, 2), "one selected row per side and two keys per side");
    Reject<ArgumentException>(() => view.Read(new([new(7, 1), new(7, 2)], 0)).Values.ToArray());
    int calls = 0;
    var computed = source.WithKey(rows, l => { calls++; return l.BasePrice / 10; }, policyId: "tens");
    Reject<ArgumentException>(() => computed.Select(row.Get(price)));
    var read = computed.Select(computed.Repeat(rows).ByKey(5).Get(price)).Read(after);
    Assert(read.Values.Single().Value is 50 && read.Values.Single().Value is 50 && calls == 2, "computed key cache");
    Console.WriteLine($"{route}  reorder + modified, keys/prices {reads}, selected price 50 + tax 5, computed keys {calls}");
}

static void Measure(string route, StructureView<Order> view)
{
    var a = new Order(Enumerable.Range(0, 512).Select(i => new Line(i, i)).ToArray(), 100);
    var b = new Order(Enumerable.Range(0, 512).Select(i => new Line(i, i + (i % 64 == 0 ? 1 : 0))).ToArray(), 100);
    for (int i = 0; i < 128; i++) Run();
    const int iterations = 30;
    var times = new double[11];
    var sizes = new long[times.Length];
    for (int batch = 0; batch < times.Length; batch++)
    {
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < iterations; i++) Run();
        times[batch] = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds / iterations;
        sizes[batch] = (GC.GetAllocatedBytesForCurrentThread() - allocated) / iterations;
    }
    Console.WriteLine($"{route}  {times.Order().ElementAt(5):F1} us  {sizes.Order().ElementAt(5)} B");
    void Run()
    {
        Line.Reset();
        Assert(view.Compare(a, b).Changes.Count() == 8 && Line.Counts == (1024, 1024), "benchmark");
    }
}

static void CheckPolicyChange()
{
    var item = StructureView.From<CodeLine>("line");
    StructureView<Invoice> Define(StringComparer comparer, string? policyId) =>
        StructureView.Define<Invoice>("invoice", b =>
            b.Repeat("Lines", i => i.Lines, row => row.Code, item, comparer, policyId));
    var source = StructureView.From<Invoice>("invoice");
    var originalRows = source.Repeat<CodeLine>("Lines");
    var code = originalRows.Element.Field<string>("Code");
    var exact = source.WithKey(originalRows, code, StringComparer.Ordinal, "exact");
    var ignore = source.WithKey(originalRows, code, StringComparer.OrdinalIgnoreCase, "ignore-case");
    Assert(Snapshot(exact).Compare(Snapshot(ignore)).Single().After!.KeyPolicyId == "ignore-case", "transformed policy");
    var exactRow = exact.Repeat(originalRows).ByKey("A").Get(originalRows.Element.Field<int>("Price"));
    Reject<ArgumentException>(() => ignore.Select(exactRow));
    var original = Define(StringComparer.Ordinal, "exact");
    var changed = Define(StringComparer.OrdinalIgnoreCase, "ignore-case");
    var rows = original.Repeat<CodeLine>("Lines");
    var selected = original.Select(rows.ByKey("A").Get(item.Field<int>("Price")));
    var input = new Invoice([new("a", 5)]);
    Assert(selected.Read(input).Values.Single().Status == StructureValueStatus.Missing, "exact");
    Assert(changed.RestoreSelection(selected.SaveSelection()).Read(input).Values.Single().Status == StructureValueStatus.Present,
        "selection alone cannot check policies");
    var oldDefinition = Snapshot(original);
    var newDefinition = Snapshot(changed);
    var diff = oldDefinition.Compare(newDefinition).Single();
    Assert(diff.Before?.KeyPolicyId == "exact" && diff.After?.KeyPolicyId == "ignore-case", "policy ID changed");
    var undeclared = Snapshot(Define(StringComparer.Ordinal, null));
    Assert(undeclared.Version == 1 && undeclared.Compare(oldDefinition).Single().Before?.KeyPolicyId is null, "old document");
    Assert(undeclared.Compare(Snapshot(Define(StringComparer.OrdinalIgnoreCase, null))).Count == 0, "unknown policies");
    var tampered = JsonNode.Parse(oldDefinition.ToJson())!;
    tampered["version"] = 1;
    Reject<ArgumentException>(() => StructureDefinitionSnapshot.FromJson(tampered.ToJsonString()));
    Console.WriteLine("A / a  Missing → Present, policy difference exact → ignore-case");
}

static StructureDefinitionSnapshot Snapshot<T>(StructureView<T> view)
    => StructureDefinitionSnapshot.FromJson(view.ExportStructure(t => t.FullName!).ToJson());

static void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}.");
}

static void Assert(bool test, string name)
{
    if (!test) throw new Exception($"{name} failed. ID, price calls {Line.Counts}");
}

[GenerateStructureView("orders")]
internal sealed record Order(IReadOnlyList<Line> Lines, int Shipping)
{
    [StructureIgnore]
    public int Secret => throw new InvalidOperationException("Ignored");
}

internal sealed class Line(int id, int price)
{
    private static int idCalls, priceCalls;
    internal static void Reset() => idCalls = priceCalls = 0;
    internal static (int, int) Counts => (idCalls, priceCalls);
    internal int BasePrice => price;
    public int Id { get { idCalls++; return id; } }
    public int Price { get { priceCalls++; return price; } }
}

internal sealed record CodeLine(string Code, int Price);
internal sealed record Invoice(IReadOnlyList<CodeLine> Lines);
