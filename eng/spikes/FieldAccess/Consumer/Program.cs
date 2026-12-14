using System.Diagnostics;
using System.Globalization;
using Immutive.StructuralView;
using OrderExample;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var before = new Order(new(1200m), [new(7, 100m, 1), new(8, 25m, 1)]);
var after = new Order(new(1500.5m), [new(7, 50m, 2), new(8, 40m, 1)]);
var ja = CultureInfo.GetCultureInfo("ja-JP");
var style = new StructureStyle { UICulture = ja, Culture = ja, PathSeparator = "・" };

#if SV_TRIAL_FIELDS
static StructureView<Order> Prepare()
{
    var fields = Order.Fields;
    var line = fields.Lines.ByKey(7);
    return Order.StructureView.Select(fields.Shipping.Cost, line.UnitPrice, line.Subtotal);
}

var root = Order.StructureView;
var lines = Order.Fields.Lines;
var match = lines.WhereDisplayValue(lines.UnitPrice, style, text => text == "100");
Check(root.Select(match.UnitPrice).Compare(before, after).Changes.Single().After!.Value is 50m);
Check(root.Select(lines.All().UnitPrice).Read(after).Values.Count() == 2);
var shop = new Shop(after, before, [before, after]);
var s = Shop.Fields;
var sales = Shop.StructureView.Select(s.Current.Shipping.Cost, s.Previous.Shipping.Cost,
    s.History.ByIndex(1).Lines.ByKey(7).UnitPrice);
Check(sales.Read(shop).Values.Select(v => v.Value).SequenceEqual([1500.5m, 1200m, 50m]));
Check(ReservedStructure.View.Select(ReservedStructure.Fields.Source, ReservedStructure.Fields.node0)
    .Read(new("one", 2, "three", 4, 5)).Values.Select(v => v.Value).SequenceEqual(["three", 5]));
Check(RejectDefault(lines, value => value.All()));
Check(RejectDefault(lines.ByKey(7), value => value.UnitPrice));
static bool RejectDefault<T>(T example, Func<T, object> get) where T : struct
{
    try { _ = get(default); return false; }
    catch (InvalidOperationException) { return true; }
}
var part = new Part(1, 20m, [new(2, 30m, [new(3, 40m, [])])]);
var parts = Part.StructureView.Select(Part.Fields.Children.ByKey(2).Children.All().Price);
Check(parts.Read(part).Values.Single().Value is 40m);
Check(Part.StructureView.RestoreSelection(parts.SaveSelection()).Read(part).Values.Single().Value is 40m);
Check(Stock.StructureView.Select(Stock.Fields.Left.Right.Left.Right.Value).IsSelected);
Check(ReferenceEquals(Order.StructureView, root));
#if !NATIVE_CHECK
Check(typeof(Order).GetProperty("StructureView") is null);
Check(typeof(Customer).GetProperty("StructureView")?.GetValue(null) == Customer.StructureView);
#endif
#if BAD_CALLS
_ = Order.Fields.Lines.ByKey("7");
_ = Order.Fields.Lines.ByIndex(0);
_ = Order.StructureView.Select(Order.Fields.Lines.UnitPrice);
_ = Part.StructureView.Select(Part.Fields.Children.Price);
#endif
#else
static StructureView<Order> Prepare()
{
    var fields = OrderStructure.Fields;
    var line = fields.Lines.ByKey(7);
    var item = OrderStructure.Children.Lines.Fields;
    return OrderStructure.View.Select(fields.Shipping.Get(OrderStructure.Children.Shipping.Fields.Cost),
        line.Get(item.UnitPrice), line.Get(item.Subtotal));
}
var root = OrderStructure.View;
#endif
var selected = Prepare();
var snapshot = selected.SaveSelection();
if (args is [var file, "save"]) File.WriteAllText(file, snapshot);
if (args is [var old, "restore"])
{
    Check(File.ReadAllText(old) == snapshot);
    Check(root.RestoreSelection(File.ReadAllText(old)).Compare(before, after).Changes.Count() == 2);
}
Check(selected.Read(after).Values.Select(v => v.Value).SequenceEqual([1500.5m, 50m, 100m]));
var changes = selected.Compare(before, after);
Check(changes.Changes.Count() == 2);
Check(changes.RenderMarkdown(style).Contains("明細・7・単価"));
#if !NATIVE_CHECK
var reflected = StructureView.From<Order>("orders").RestoreSelection(snapshot);
Check(changes.RenderMarkdown(style) == reflected.Compare(before, after).RenderMarkdown(style));
var companion = typeof(OrderStructure);
var exported = companion.Assembly.GetExportedTypes()
    .Where(t => t == companion || t.FullName!.StartsWith(companion.FullName + "+", StringComparison.Ordinal))
    .ToArray();
Console.WriteLine($"# Order exported {exported.Length} types including compiler-generated metadata");
#if SV_PAIR
static StructureView<Order> Original()
{
    var fields = OrderBaseline.Fields;
    var line = fields.Lines.ByKey(7);
    var item = OrderBaseline.Children.Lines.Fields;
    return OrderBaseline.View.Select(fields.Shipping.Get(OrderBaseline.Children.Shipping.Fields.Cost),
        line.Get(item.UnitPrice), line.Get(item.Subtotal));
}
var original = Original();
Check(original.SaveSelection() == snapshot);
Check(original.Compare(before, after).RenderMarkdown(style) == changes.RenderMarkdown(style));
Console.WriteLine("action base_us trial_us paired_ratio base_B trial_B");
Pair("path", () => OrderBaseline.Fields.Lines.ByKey(7).Get(OrderBaseline.Children.Lines.Fields.UnitPrice),
    () => Order.Fields.Lines.ByKey(7).UnitPrice, 1024);
Pair("select", Original, Prepare, 128);
Pair("read", () => original.Read(after).Values.Count(), () => selected.Read(after).Values.Count(), 256);
Pair("compare", () => original.Compare(before, after).Changes.Count(),
    () => selected.Compare(before, after).Changes.Count(), 128);
#endif
#else
Console.WriteLine("Native AOT selection, comparison, restore and display PASS");
#endif

static void Check(bool ok, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ok))] string? call = null)
{
    if (!ok) throw new InvalidOperationException(call);
}

#if SV_PAIR
static void Pair<T>(string name, Func<T> baseline, Func<T> trial, int count)
{
    (double Time, long Bytes) Sample(Func<T> operation)
    {
        T value = default!;
        long start = GC.GetAllocatedBytesForCurrentThread();
        long time = Stopwatch.GetTimestamp();
        for (int j = 0; j < count; j++) value = operation();
        long elapsed = Stopwatch.GetTimestamp() - time;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        GC.KeepAlive(value);
        return (elapsed * 1_000_000d / Stopwatch.Frequency / count, allocated / count);
    }

    const int rounds = 21;
    var a = new (double Time, long Bytes)[rounds];
    var b = new (double Time, long Bytes)[rounds];
    for (int warm = 0; warm < 4; warm++)
    {
        Sample(baseline);
        Sample(trial);
    }
    for (int i = 0; i < rounds; i++)
    {
        if (i % 2 == 0) a[i] = Sample(baseline);
        b[i] = Sample(trial);
        if (i % 2 != 0) a[i] = Sample(baseline);
    }

    static TNumber Mid<TNumber>(IEnumerable<TNumber> samples) => samples.Order().ElementAt(rounds / 2);
    var ratio = Mid(a.Zip(b, (left, right) => right.Time / left.Time));
    Console.WriteLine($"{name} {Mid(a.Select(v => v.Time)):F3} {Mid(b.Select(v => v.Time)):F3} {ratio:F3} " +
        $"{Mid(a.Select(v => v.Bytes))} {Mid(b.Select(v => v.Bytes))}");
}
#endif
