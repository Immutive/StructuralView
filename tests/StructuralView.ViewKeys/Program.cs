using System.Globalization;
using System.Text.Json.Nodes;
using Immutive.StructuralView;
using OrderFlow;

var fields = Order.StructureFields;
var generated = Order.StructureSchema;
var byId = generated.WithKey(fields.Lines.Source, fields.Lines.Id, policyId: "line-id");
var lines = byId.GetRepeat(fields.Lines.Source);
var chosen = byId.Select(fields.Shipping, lines.ByKey(7).Get(fields.Lines.Price));
var before = new Order([new(7, 100), new(8, 20)], 500);
var after = new Order([new(8, 20), new(7, 50)], 500);
Assert(chosen.Compare(before, after).Changes.Single().After!.Value is 50, "price by ID");
var saved = chosen.SaveSelection();

var reflected = StructureSchema.From<Order>("orders");
Check("generated", generated, fields.Lines.Source, saved);
Check("reflection", reflected, reflected.GetRepeat<Line>("Lines"), saved);

var source = StructureSchema.From<Invoice>("invoice");
var originalRows = source.GetRepeat<CodeLine>("Lines");
var code = originalRows.Element.GetField<string>("Code");
var exact = source.WithKey(originalRows, code, StringComparer.Ordinal, "exact");
var ignore = source.WithKey(originalRows, code, StringComparer.OrdinalIgnoreCase, "ignore-case");
CheckPolicyChange();
CheckNestedAndUnrelated();
CheckLegacy(generated, byId, after);
CheckConcreteCollection();
CollectionKeys.Run(StructureSchema.From<Stock>("stock"));
CollectionKeys.CheckSelectedPrice();
CheckOrigins();
var orderSelection = OrderExample.Run(Cart.StructureSchema, Cart.StructureFields.Lines.Source);
var cart = StructureSchema.From<Cart>("cart");
OrderExample.Run(cart, cart.GetRepeat<CartLine>("Lines"), orderSelection);

void Check(string route, StructureSchema<Order> source, StructureRepeat<Order, Line> rows, string json)
{
    Line.Reset();
    var id = rows.Element.GetField<int>("Id");
    var price = rows.Element.GetField<int>("Price");
    var first = rows.ByIndex(0).Get(price);
    var indexed = source.Select(first);
    var keyed = source.WithKey(rows, id, policyId: "line-id");
    var keyedRows = keyed.GetRepeat(rows);
    var restored = keyed.RestoreSelection(json);
    Assert(restored.SaveSelection() == json, "common format for generated and reflection");
    Assert(keyed.GetFields().Single(f => f.MemberId == "Lines").KeyType == typeof(int), "keyed");
    Assert(source.GetFields().Single(f => f.MemberId == "Lines").KeyType is null, "original unchanged");
    Assert(keyed.GetFields().All(f => f.MemberId != "Secret"), "ignored member");
    Assert(Snapshot(keyed).Compare(Snapshot(byId)).Count == 0, "same definition");
    Reject<ArgumentException>(() => source.RestoreSelection(json));
    Reject<ArgumentException>(() => keyed.RestoreSelection(indexed.SaveSelection()));
    Reject<ArgumentException>(() => keyed.Select(first));
    Reject<ArgumentException>(() => keyed.RestoreSelection(source.Select(rows.All().Get(price)).SaveSelection()));
    Reject<ArgumentException>(() => source.WithKey(rows, id, policyId: " "));
    Reject<ArgumentException>(() => keyedRows.ByIndex(0));
    Reject<ArgumentException>(() => keyedRows.ByKey("7"));
    Reject<ArgumentException>(() => keyed.WithKey(keyedRows, id));
    Reject<InvalidOperationException>(() => indexed.WithKey(rows, id));
    Reject<ArgumentException>(() => source.WithKey(rows, StructureSchema.From<Line>("other").GetField<int>("Id")));
    Assert(Line.Counts == (0, 0), "definition and restore must not touch input");
    Assert(indexed.Read(after).Values.Single().Value is 20, "old schema still positional");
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
    var extendedRows = extended.GetRepeat(rows);
    var tax = extendedRows.Element.GetField<int>("Tax");
    var schema = extended.Select(row.Get(price), row.Get(id), row.Get(tax));
    var result = extended.RestoreSelection(schema.SaveSelection()).Compare(before, after);
    Assert(result.After.Values.Select(v => (int)v.Value!).SequenceEqual([50, 7, 5]), "extend + select");
    Assert(result.Changes.Count() == 2, "same row changed fields");
    Assert(Line.Counts == (4, 2), "one selected row per side and two keys per side");
    Reject<ArgumentException>(() => schema.Read(new([new(7, 1), new(7, 2)], 0)).Values.ToArray());
    int calls = 0;
    var computed = source.WithKey(rows, l => { calls++; return l.BasePrice / 10; }, policyId: "tens");
    Reject<ArgumentException>(() => computed.Select(row.Get(price)));
    Reject<ArgumentException>(() => computed.RestoreSelection(json));
    var read = computed.Select(computed.GetRepeat(rows).ByKey(5).Get(price)).Read(after);
    Assert(read.Values.Single().Value is 50 && read.Values.Single().Value is 50 && calls == 2, "computed key cache");
    Console.WriteLine($"{route}  reorder + modified, keys/prices {reads}, selected price 50 + tax 5, computed keys {calls}");
}

void CheckPolicyChange()
{
    var item = StructureSchema.From<CodeLine>("line");
    StructureSchema<Invoice> Define(StringComparer comparer, string? policyId) =>
        StructureSchema.Define<Invoice>("invoice", b =>
        {
            b.Scalar("Code", i => i.Code);
            b.Repeat("Lines", i => i.Lines, row => row.Code, item, comparer, policyId);
        });
    var price = originalRows.Element.GetField<int>("Price");
    var exactRow = exact.GetRepeat(originalRows).ByKey("A").Get(price);
    Reject<ArgumentException>(() => ignore.Select(exactRow));
    var original = Define(StringComparer.Ordinal, "exact");
    var changed = Define(StringComparer.OrdinalIgnoreCase, "ignore-case");
    var rows = original.GetRepeat<CodeLine>("Lines");
    var selected = original.Select(rows.ByKey("A").Get(item.GetField<int>("Price")));
    var input = new Invoice([new("a", 5)]);
    Assert(selected.Read(input).Values.Single().Status == StructureValueStatus.Missing, "case-sensitive");
    Assert(ignore.Select(ignore.GetRepeat(originalRows).ByKey("A").Get(price)).Read(input).Values.Single().Value is 5, "ignore-case");
    var saved = selected.SaveSelection();
    Assert(saved == exact.Select(exactRow).SaveSelection(), "same policy and selector across definitions");
    Assert(exact.RestoreSelection(saved).SaveSelection() == saved, "same policy roundtrip");
    Reject<ArgumentException>(() => ignore.RestoreSelection(saved));
    Reject<ArgumentException>(() => changed.RestoreSelection(saved));
    var undeclared = Define(StringComparer.Ordinal, null);
    Reject<ArgumentException>(() => undeclared.RestoreSelection(saved));
    var unspecified = undeclared.Select(undeclared.GetRepeat<CodeLine>("Lines").ByKey("A").Get(item.GetField<int>("Price"))).SaveSelection();
    Reject<ArgumentException>(() => original.RestoreSelection(unspecified));
    Assert(undeclared.RestoreSelection(unspecified).SaveSelection() == unspecified, "unspecified rules");
    var oldDefinition = Snapshot(original);
    var newDefinition = Snapshot(changed);
    var diff = oldDefinition.Compare(newDefinition).Single();
    Assert(diff.Before?.KeyPolicyId == "exact" && diff.After?.KeyPolicyId == "ignore-case", "policy ID changed");
    Assert(Snapshot(exact).Compare(oldDefinition).Count == 0, "same result across definitions");
    Assert(Snapshot(undeclared).Compare(oldDefinition).Single().Before?.KeyPolicyId is null, "policy declared");
    Assert(Snapshot(undeclared).Compare(Snapshot(Define(StringComparer.OrdinalIgnoreCase, null))).Count == 0, "unverified rules");
    var tampered = JsonNode.Parse(oldDefinition.ToJson())!;
    tampered["version"] = 1;
    Reject<ArgumentException>(() => StructureDefinitionSnapshot.FromJson(tampered.ToJsonString()));
    var document = JsonNode.Parse(saved)!;
    Assert(document["viewId"]!.GetValue<string>() == original.Id, "schema ID in saved selection");
    var selector = document["selection"]!["selections"]![0]!["elementSelectors"]![0]!;
    selector.AsObject().Remove("match");
    Reject<ArgumentException>(() => original.RestoreSelection(document.ToJsonString()));
    Console.WriteLine("A と a の扱いが変わったため、保存した選択の復元を拒否しました。");
}

static void CheckNestedAndUnrelated()
{
    var line = StructureSchema.From<CodeLine>("line");
    var value = line.GetField<int>("Price");
    StructureSchema<Batch> Build(string outer, string inner, string extra)
    {
        var invoice = StructureSchema.Define<Invoice>("invoice", b =>
            b.Repeat("Lines", i => i.Lines, l => l.Code, line, policyId: inner));
        return StructureSchema.Define<Batch>("batch", b =>
        {
            b.Repeat("Invoices", x => x.Invoices, i => i.Code, invoice, policyId: outer);
            b.Repeat("Extra", x => x.Extra, l => l.Code, line, policyId: extra);
        });
    }
    var source = Build("outer", "inner", "other");
    var invoices = source.GetRepeat<Invoice>("Invoices");
    var nested = invoices.All().Repeat(invoices.Element.GetRepeat<CodeLine>("Lines"));
    var saved = source.Select(nested.ByKey("A").Get(value)).SaveSelection();
    Reject<ArgumentException>(() => Build("new", "inner", "other").RestoreSelection(saved));
    Reject<ArgumentException>(() => Build("outer", "new", "other").RestoreSelection(saved));
    Assert(Build("outer", "inner", "new").RestoreSelection(saved).SaveSelection() == saved, "unrelated rule");
    var mapped = source.MapSource<Batch>(x => x);
    Assert(mapped.RestoreSelection(saved).SaveSelection() == saved, "mapping preserves both scopes");
}

static void CheckConcreteCollection()
{
    var source = StructureSchema.From<Receipt>("receipts");
    var original = source.GetRepeat<Line>("Lines");
    var keyed = source.WithKey(original, original.Element.GetField<int>("Id"));
    var item = keyed.Read(new([new(1, 2)])).Root.Children.Single();
    Assert(item.ValueType == typeof(Line[]) && item.Children[0].Path[^1].Key is 1, "array type retained");
    Assert(keyed.Read(new(null)).Root.Children.Single().ValueType == typeof(Line[]), "null array type retained");
}

static void CheckOrigins()
{
    var generated = Shipment.StructureSchema;
    var fields = Shipment.StructureFields.Lines;
    var reflected = StructureSchema.From<Shipment>("shipment");
    var item = StructureSchema.Define<Delivery>("delivery", b =>
    {
        b.Scalar("Id", i => i.Id);
        b.Scalar("Count", i => i.Count);
    });
    var manual = StructureSchema.Define<Shipment>("shipment", b =>
        b.Repeat("Lines", s => s.Lines, d => d.Id, item));
    var saved = generated.Select(fields.ByKey(1).Count).SaveSelection();
    Assert(saved == reflected.RestoreSelection(saved).SaveSelection(), "attribute/Reflection");
    Assert(saved == manual.RestoreSelection(saved).SaveSelection(), "attribute/manual");
    Assert(Snapshot(generated).Compare(Snapshot(manual)).Count == 0, "same structure");
}

static void CheckLegacy(StructureSchema<Order> indexed, StructureSchema<Order> keyed, Order after)
{
    Assert(indexed.RestoreSelection(Legacy.Scalar).Read(after).Values.Single().Value is 500, "legacy scalar");
    Assert(indexed.RestoreSelection(Legacy.Index).Read(after).Values.Single().Value is 50, "legacy index");
    Reject<ArgumentException>(() => keyed.RestoreSelection(Legacy.Index));
    Reject<ArgumentException>(() => keyed.RestoreSelection(Legacy.Key));
    Reject<ArgumentException>(() => keyed.RestoreSelection(Legacy.All));
    Reject<ArgumentException>(() => indexed.RestoreSelection(Legacy.All));
    var previous = StructureDefinitionSnapshot.FromJson(Legacy.Definition);
    Assert(previous.Version == 1 && StructureDefinitionSnapshot.FromJson(previous.ToJson()).Version == 1, "legacy definition");
    var diff = previous.Compare(keyed.ExportStructure(t => t.Name));
    Assert(diff.Any(d => d.Before?.KeyPolicyId is null && d.After?.KeyPolicyId == "line-id"), "unknown → explicit");
}

static StructureDefinitionSnapshot Snapshot<T>(StructureSchema<T> schema)
    => StructureDefinitionSnapshot.FromJson(schema.ExportStructure(t => t.FullName!).ToJson());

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

[GenerateStructureSchema("orders")]
internal sealed record Order(IReadOnlyList<Line> Lines, int Shipping)
{
    [StructureSchemaIgnore]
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
internal sealed record Invoice(IReadOnlyList<CodeLine> Lines, int Code = 0);
internal sealed record Batch(IReadOnlyList<Invoice> Invoices, IReadOnlyList<CodeLine> Extra);
internal sealed record Receipt(Line[]? Lines);

[GenerateStructureSchema("shipment")]
internal sealed record Shipment(IReadOnlyList<Delivery> Lines);
internal sealed record Delivery([property: StructureSchemaKey] int Id, int Count);
