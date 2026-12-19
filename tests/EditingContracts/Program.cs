using LegacyOrders;
using ReflectionEditing;
using Immutive.StructuralView.Editing;
using EditingDomain;
using Immutive.StructuralView;
static async Task CheckOrders(bool measure)
{
    var start = System.Diagnostics.Stopwatch.GetTimestamp();
    var adapter = new OrderEditor((o, lines) => o.Replace(lines));
    var cold = System.Diagnostics.Stopwatch.GetElapsedTime(start);
    var order = new Order("East", [new(7, 5m, 1), new(8, 4m, 2)]);
    var shipment = new Shipment(new(10, 20), [new(7, 5m, 1), new(8, 4m, 2)], 5m, "box");
    var legacy = adapter.Begin(order);
    var generated = Shipment.StructureSchema.BeginEdit(shipment);
    Check(!typeof(Order).Assembly.GetReferencedAssemblies().Any(a => a.Name!.Contains("StructuralView")),
        "Independent DLL");
    static void Deny<E>(Action action) where E : Exception
    {
        try { action(); }
        catch (E) { return; }
        throw new Exception("Unsafe mapping accepted");
    }
    Deny<NotSupportedException>(() => OrderEditor.RequireShape<DeliveryWindow>("Start", "End"));
    Deny<NotSupportedException>(() => OrderEditor.RequireShape<Order>("Parcels"));
    var cells = legacy.Fields.ByKey(7);
    Deny<ArgumentException>(() => cells.Get<int>("Price"));
    Deny<ArgumentException>(() => cells.Get<int>("Id"));
    Deny<ArgumentException>(() => cells.Get<decimal>("Total"));
    Check(!legacy.HasChanges, "Rejected binding mutated draft");
    int left = 0, right = 0;
    legacy.Changed += (_, _) => left++;
    generated.Changed += (_, _) => right++;
    legacy.Batch(f => { f.ByKey(7).Get<decimal>("Price").Set(9m); f.ByKey(7).Quantity.Set(3); });
    generated.Batch(f => { f.Parcels.ByKey(7).Price.Set(9m); f.Parcels.ByKey(7).Quantity.Set(3); });
    Check(left == 1 && right == 1 && legacy.Fields.PendingRows().Single().Key == 7 &&
        generated.Fields.Parcels.PendingRows().Single().Key == 7, "Batch parity");
    Check(legacy.TryBuild(out var a, out _) && generated.TryBuild(out var b, out _) &&
        ReferenceEquals(a.Parcels[1], order.Parcels[1]) && a.ShippingLabel() == "East" &&
        a.Parcels[0].Total == b.Parcels[0].Total && a.Parcels[0].Total == 27 &&
        adapter.Schema.Compare(order, a).Changes.Count() == Shipment.StructureSchema.Compare(shipment, b).Changes.Count(),
        "Comparison, factory and sharing");
    cells.Price.SetInput("-", _ => (false, 0m));
    generated.Fields.Parcels.ByKey(7).Price.SetInput("-", _ => (false, 0m));
    Check(legacy.HasInvalidInput && generated.HasInvalidInput && !legacy.TryBuild(out _, out _) &&
        !generated.TryBuild(out _, out _), "Invalid input parity");
    legacy.Fields.Revert(7);
    generated.Fields.Parcels.Revert(7);
    Check(!legacy.HasChanges && !generated.HasChanges && left == right, "Undo parity");
    cells.Quantity.Set(0);
    Check(!legacy.TryBuild(out _, out var error, e => e is ArgumentOutOfRangeException) &&
        error is ArgumentOutOfRangeException, "Constructor bypass");
    cells.Quantity.Set(2);
    generated.Fields.Parcels.ByKey(7).Quantity.Set(2);
    legacy.Fields.Move(7, 1);
    generated.Fields.Parcels.Move(7, 1);
    Check(await legacy.CommitAsync((o, _) => Task.FromResult<Order?>(o)) &&
        await generated.CommitAsync((s, _) => Task.FromResult<Shipment?>(s)) &&
        legacy.Original.Parcels[1].Id == 7 && generated.Original.Parcels[1].Id == 7 &&
        legacy.Original.Parcels[1].Total == 10 && generated.Original.Parcels[1].Total == 10 &&
        !legacy.HasChanges && !generated.HasChanges, "Save parity");
    Console.WriteLine("Legacy orders: batch, validation, comparison, save");
    if (!measure) return;
    Console.WriteLine($"First adapter {cold.TotalMilliseconds:F3} ms");
    foreach (var price in new[] { legacy.Fields.ByKey(7).Price, generated.Fields.Parcels.ByKey(7).Price })
    {
        for (int i = 0; i < 1000; i++) price.Set(6 + i % 2);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        start = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < 10000; i++) price.Set(6 + i % 2);
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"Set {elapsed.TotalNanoseconds / 10000:F1} ns {bytes / 10000} B");
    }
}


static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}
static void Reject(Action action)
{
    try { action(); }
    catch (InvalidOperationException) { return; }
    throw new Exception("Stale or concurrent operation succeeded");
}

await CheckOrders(args.Contains("--measure-reflection"));
await ValidationBaseline.Run();
await DeclaredValidation.Run();
if (args.Contains("--measure-validation")) DeclaredValidation.Measure(args.Contains("--annotations"));
Check(typeof(Shipment).Assembly != typeof(Program).Assembly, "Separate application");
Check(!typeof(StructureSchema).Assembly.GetReferencedAssemblies().Any(a =>
    a.Name!.Contains("Editing") || a.Name.Contains("AspNetCore")), "Core dependency");
var original = new Shipment(new(10, 20), [new(7, 5m, 1), new(8, 4m, 2)], 5m, "box");
var schema = Shipment.StructureSchema;
var edit = schema.BeginEdit(original);
var rows = edit.Fields.Parcels;
var price = rows.ByKey(7).Price;
int notifications = 0;
var views = new List<decimal>();
edit.Changed += (_, _) => notifications++;
void View(object? sender, EventArgs e) => views.Add(edit.Fields.Parcels.ByKey(7).Price.Value);
edit.Changed += View;
price.Set(5.00m);
Check(notifications == 0 && !edit.HasChanges, "Ignore representation");
edit.Batch(f =>
{
    var line = f.Parcels.ByKey(7);
    line.Price.Set(9m);
    line.Quantity.Set(3);
    f.Note.Set(null);
});
Check(notifications == 1 && views.SequenceEqual([9m]), "One refresh per batch");
price.Set(9m);
Check(notifications == 1, "Repeat");
edit.Changed -= View;
price.Set(5.00m);
Check(views.Count == 1 && notifications == 2, "Unsubscribe");
Check(edit.TryBuild(out var next, out _) && next.Parcels[0].Total == 15m && next.Note == null &&
    ReferenceEquals(next.Window, original.Window) && ReferenceEquals(next.Parcels[1], original.Parcels[1]) &&
    decimal.GetBits(next.Parcels[0].Price).SequenceEqual(decimal.GetBits(5m)) &&
    original.Parcels[0].Quantity == 1 && original.Note == "box", "Mixed edit and sharing");
edit.Fields.Note.Revert();
rows.Revert(7);
Check(!edit.HasChanges && edit.TryBuild(out next, out _) && ReferenceEquals(next, original), "Revert row");

Check(!await edit.CommitAsync((_, _) => throw new Exception("No-op save")), "Skip no-op");
var rounded = schema.BeginEdit(original with { Fee = 1.23456789m });
Check(rounded.Fields.Fee.Value.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) == "1.235" &&
    rounded.TryBuild(out var preserved, out _) && preserved.Fee == 1.23456789m, "Display precision");
var window = edit.Fields.Window;
window.Start.Set(30);
Check(!edit.TryBuild(out _, out var failure, ex => ex is ArgumentOutOfRangeException) &&
    failure is ArgumentOutOfRangeException, "Reject invalid interval");
window.End.Set(40);
Check(edit.TryBuild(out next, out _) && next.Window.Start == 30 && next.Window.End == 40 &&
    next.Parcels == original.Parcels, "Recover");
window.Revert();
Check(!edit.HasChanges, "Revert group");
price.Set(6m);
Check(!price.SetInput("1e-", _ => (false, 0m)) && price.InvalidText == "1e-" &&
    price.Value == 6 && edit.HasInvalidInput && !edit.TryBuild(out _, out _), "Invalid text");
Check(!await edit.CommitAsync((_, _) => throw new Exception("Invalid save")), "Invalid input blocks saving");
Check(price.SetInput("7", _ => (true, 7m)) && price.InvalidText == null, "Repair");
rows.Move(7, 1);
var beforeFailure = notifications;
Reject(() => edit.Batch(f =>
{
    f.Parcels.Remove(7);
    f.Parcels.Add(new(9, 10m, 1));
    throw new InvalidOperationException();
}));
Check(notifications == beforeFailure && edit.TryBuild(out next, out _) &&
    next.Parcels[1].Id == 7 && price.Value == 7m && rows.Count == 2, "Atomic rollback");
rows.Add(new(9, 1m, 1));
var removed = rows.ByKey(9);
rows.Remove(9);
rows.Add(new(9, 2m, 1));
Reject(() => removed.Price.Set(88));
rows.RevertAll();
Check(!edit.HasChanges, "Revert collection");
edit.Fields.Fee.Set(11m);
Check(!await edit.CommitAsync((_, _) => Task.FromResult<Shipment?>(null)) &&
    edit.Original == original && edit.HasChanges, "Conflict");
try { await edit.CommitAsync((_, _) => throw new IOException()); }
catch (IOException) { }
Check(!edit.IsSaving && edit.HasChanges && edit.Original == original, "Exception");
var started = notifications;
try
{
    await edit.CommitAsync((_, _) => Task.FromCanceled<Shipment?>(new CancellationToken(true)));
    throw new Exception("Expected cancellation");
}
catch (OperationCanceledException) { }
Check(notifications == started + 2 && !edit.IsSaving && edit.Fields.Fee.Value == 11m &&
    ReferenceEquals(edit.Original, original), "Cancellation");
var accepted = original with { Fee = 12m };
var gate = new TaskCompletionSource<Shipment?>(TaskCreationOptions.RunContinuationsAsynchronously);
var saving = edit.CommitAsync((value, _) => value.Fee == 11m ? gate.Task : throw new Exception());
Check(edit.IsSaving, "Pending save");
Reject(() => price.Set(13m));
Reject(() => rows.Move(7, 1));
Reject(edit.Revert);
Reject(() => edit.CommitAsync((_, _) => Task.FromResult<Shipment?>(null)).GetAwaiter().GetResult());
gate.SetResult(accepted);
Check(await saving && !edit.HasChanges && ReferenceEquals(edit.Original, accepted), "Server response");
Reject(() => price.Set(55m));
Reject(() => rows.Remove(7));
Reject(() => window.Start.Set(2));
edit.Fields.Fee.Set(13m);
edit.Revert();
Check(edit.Fields.Fee.Value == 12m, "New baseline");
var exact = EqualityComparer<decimal>.Create((a,b) => decimal.GetBits(a).SequenceEqual(decimal.GetBits(b)), x => x.GetHashCode());
var fields = Shipment.StructureFields;
var reduced = schema.Without(fields.Fee).BeginEdit(original);
try
{
    reduced.Fields.Fee.Set(100m);
    throw new Exception("Removed field changed");
}
catch (ArgumentException) { }
reduced.Fields.Note.Set("Changed");
Check(reduced.TryBuild(out var subset, out _) && subset.Fee == 5m && subset.Note == "Changed",
    "Preserve excluded value");
var strict = schema.WithComparer(fields.Fee, exact, "precision")
    .Transform(fields.Parcels, p => p.WithComparer(fields.Parcels.Price, exact, "precision"));
var precise = strict.BeginEdit(original);
precise.Fields.Fee.Set(5.00m);
precise.Fields.Parcels.ByKey(7).Price.Set(5.00m);
Check(precise.Fields.Fee.IsChanged && precise.Fields.Parcels.ByKey(7).Price.IsChanged &&
    precise.TryBuild(out next, out _) && strict.Compare(original, next).HasChanges &&
    !schema.Compare(original, next).HasChanges, "Schema comparison rules");
var label = Label.StructureSchema.BeginEdit(new Label("West", "A"));
label.Fields.Text.Set("B");
Check(label.TryBuild(out var printed, out _) && printed.Print() == "West/B", "Factory");
var many = schema.BeginEdit(original with
{
    Parcels = [.. Enumerable.Range(1, 300).Select(i => new Parcel(i, 1m, 1))]
});
var large = many.Fields.Parcels;
large.ByKey(1).Quantity.Set(10);
large.ByKey(300).Quantity.Set(20);
large.Remove(1);
Reject(() => large.Add(new(1, 5m, 1)));
large.Revert(1);
large.Move(300, 0);
Check(many.TryBuild(out var moved, out _) && moved.Parcels[0].Quantity == 20 &&
    moved.Parcels[1].Quantity == 1, "Restore and move indexed rows");
large.Revert(300);
Check(!many.HasChanges, "Restore sequence");

// #185: the trial editor applied the first cell before rejecting the second.
// #185 の試作では最初のセルを反映した後に次のセルを拒否していた。
var app = new ProductEditor();
var grid = app.Session;
var first = app.Bind(1, 7);
var second = app.Bind(1, 8);
var other = app.Bind(2, 7);
var pair = new EditRange([[first.Price, first.Fee]]);
var both = new EditRange([[first.Price, first.Fee], [second.Price, second.Fee]]);
var p1 = grid.Fields.Depots.ByKey(1).Products;
int refreshed = 0;
grid.Changed += (_, _) => refreshed++;
Check(pair.Copy() == "5\t1" && grid.Paste(pair, "8\t2") == PasteResult.Denied &&
    pair.Copy() == "5\t1" && !grid.HasChanges && refreshed == 0, "185 initial denial");
Check(grid.Paste(new([[first.Fee, first.Price]]), "2\t8") == PasteResult.Denied, "Reversed");
Check(grid.Paste(both, "6\t1\r\n8\t2") == PasteResult.Denied &&
    both.Copy() == "5\t1\r\n4\t2" && refreshed == 0, "Across rows");
Check(grid.Paste(pair, "7\t2\r\n") == PasteResult.Applied && pair.Copy() == "7\t2" &&
    refreshed == 1 && app.Bind(1, 7).Amount() == 9, "Retry");
Check(!other.Price.Input("-") && app.Bind(2, 7).Price.Text == "-" && other.Amount() == 4,
    "Invalid input in second view");
var prior = refreshed;
Check(grid.Paste(pair, "8\t2") == PasteResult.Denied && refreshed == prior &&
    other.Price.IsInvalid && other.Price.Text == "-" && pair.Copy() == "7\t2", "Keep pending edits");
grid.Revert();
Check(grid.Paste(new([[first.Price]]), "8") == PasteResult.Applied && !first.Fee.Input("2") &&
    first.Fee.Access.Focusable && first.Fee.Text == "1", "Price alone");
grid.Revert();
app.SetAccess(new(EditMode.Editable), false);
Check(grid.Paste(pair, "8\t2") == PasteResult.Applied, "Unrestricted");
grid.Revert();
Check(grid.Paste(both, "7\t2\n9\t-") == PasteResult.Invalid && !grid.HasChanges && !grid.HasInvalidInput,
    "Type mismatch");
Check(grid.Paste(pair, "7\t101") == PasteResult.Invalid && grid.Paste(pair, "7") == PasteResult.Shape &&
    grid.Paste(pair, "\"7\t2") == PasteResult.Shape && !grid.HasChanges, "Bounds");
var filtered = app.Filter("P", 4).OrderByDescending(r => r.Amount()).ThenBy(r => r.Id).ToArray();
Check(!grid.HasChanges && filtered.Length == 2, "Sort leaves storage intact");
var frozen = new EditRange(filtered.Select(r => new[] { r.Price }));
Check(grid.Paste(frozen, "1\n2") == PasteResult.Applied && !app.Filter("P", 4).Any() &&
    first.Price.Text == "1" && second.Price.Text == "2" && other.Price.Text == "3", "Stable filtered targets");
Check(app.Filter().GroupBy(r => r.Depot).First().Sum(r => r.Amount()) == 6m, "All-page total");
app.SetAccess(new(EditMode.ReadOnly), true);
Check(!first.Price.Input("5") && first.Price.Access.Focusable && pair.Copy() == "1\t1" &&
    grid.Paste(pair, "6\t1") == PasteResult.Denied, "Read-only");
app.SetAccess(new(EditMode.Disabled), true);
Check(!first.Price.Access.Focusable && first.Price.Text == "1" && pair.Copy() == null, "Disabled");
app.SetAccess(new(EditMode.Hidden), true);
Check(first.Price.Text == null && !first.Price.IsChanged && !app.Filter().Any() && pair.Copy() == null &&
    !await grid.CommitConfirmedAsync((_, _) => throw new Exception("Denied save")), "Hidden");
app.SetAccess(new(EditMode.Editable, false), true);
Check(first.Price.Text == "1" && first.Price.Input("9") && pair.Copy() == null, "Copy independent");
grid.Revert();
app.SetAccess(new(EditMode.Editable), true);
var name = p1.ByKey(7).Name.Bind(() => app.Access, v => v, s => (true, s));
var single = new EditRange([[name]]);
foreach (var text in new[] { "a\tb", "x\r\ny", "a\"b", "", "=1+1", " @x", "'=x", "-1", "+x" })
{
    name.Input(text);
    var tsv = single.Copy()!;
    if (text == "=1+1") Check(tsv == "'=1+1", "Formula escape");
    name.Input("X");
    Check(grid.Paste(single, tsv) == PasteResult.Applied && name.Text == text, "TSV " + text);
}
var computed = p1.ByKey(7).Price.Bind(() => app.Access, v => (2 * v).ToString());
Check(!computed.Input("5") && grid.Paste(new([[computed]]), "1") == PasteResult.Denied, "Computed");
grid.Revert();
p1.Add(new(9, "Bag", 10m, 2));
var oldRange = new EditRange([[app.Bind(1, 9).Price]]);
p1.Remove(9);
p1.Add(new(9, "Box", 11m, 2));
Check(grid.Paste(oldRange, "9") == PasteResult.Stale && oldRange.Copy() == null, "Reused key");
p1.RevertAll();
p1.Remove(7);
p1.Remove(8);
Check(grid.Problems.Any(p => p.Message == "count"), "Minimum");
p1.RevertAll();
for (int i = 20; i < 29; i++) p1.Add(new(i, "Pen", 5, 1));
Check(grid.Problems.Any(p => p.Message == "count") && grid.Problems.Any(p => p.Message == "duplicate"),
    "Maximum and duplicates");
grid.Revert();
first.Price.Input("501");
Check(!await grid.CommitAsync((_, _) => throw new Exception("Warning")) &&
    await grid.CommitConfirmedAsync((v, _) => Task.FromResult<Dispatch?>(v)) &&
    grid.Paste(pair, "5\t1") == PasteResult.Stale, "Confirmed warning and expired view");
var guarded = new ProductEditor();
var firstRow = guarded.Bind(1, 7);
Check(guarded.Session.Paste(new([[firstRow.Price, guarded.Bind(1, 7).Price]]), "2\t4") ==
    PasteResult.Shape && firstRow.Price.Text == "5", "No duplicate target");
guarded.SetExpress(true);
Check(guarded.Session.Problems.Any(p => p.Message == "carrier") &&
    !guarded.Carriers.Contains("Ground") && guarded.MaxFee == 10, "Required and options");
guarded.SelectCarrier("Ground");
Check(guarded.Session.Fields.Carrier.Value == null, "Unavailable choice");
guarded.SelectCarrier("Air");
Check(!guarded.Session.Problems.Any() && guarded.Session.Paste(new([[firstRow.Fee]]), "11") ==
    PasteResult.Invalid && firstRow.Fee.Text == "1", "Conditional bounds");
firstRow.Price.Input("6");
int clone = guarded.Duplicate(1, 7)!.Value;
var copied = guarded.Bind(1, clone);
firstRow.Price.Input("4");
Check(copied.Price.Text == "6" && copied.Id != firstRow.Id, "Duplicate takes a snapshot");
var nested = guarded.Session.Fields.Depots.ByKey(1).Products;
nested.Move(clone, 0);
Check(nested.Keys()[0] == clone && copied.Price.Input("3"), "Move within nested group");
nested.Revert(clone);
Check(nested.Count == 2 && new EditRange([[copied.Price]]).Copy() is null, "Undo duplicate");
var interval = schema.BeginEdit(original);
EditCell Number(EditField<int> field) => field.Bind(() => new(EditMode.Editable), n => n.ToString(),
    s => (int.TryParse(s, out var n), n));
var times = new EditRange([[Number(interval.Fields.Window.Start), Number(interval.Fields.Window.End)]]);
Check(interval.Paste(times, "25\t24", e => e is ArgumentOutOfRangeException) == PasteResult.Invalid &&
    !interval.HasChanges && interval.Paste(times, "25\t30") == PasteResult.Applied,
    "Validate complete interval with the domain constructor");
var generated = Shipment.StructureSchema.Editor().Begin(original);
var visitor = new InspectEditor();
((IEditFields)generated.Fields).Visit(visitor);
Check(generated.RepeatId(fields.Parcels.Source) == visitor.TableId, "Typed table address");
try
{
    grid.RepeatId(Dispatch.StructureFields.Depots.ByKey(1).Products.Source);
    throw new Exception("An outer row selector must not be discarded");
}
catch (ArgumentException) { }
var priceColumn = generated.FieldId(fields.Parcels.All().Price);
Check(visitor.Editable.Count(m => m.Id == priceColumn) == 2 &&
    visitor.Editable.Select(m => m.Address).Distinct().Count() == visitor.Editable.Count &&
    visitor.ReadOnly.SequenceEqual(["7", "5", "8", "8"]), "Typed visitor and computed columns");
Check(generated.Fields.Parcels.ByKey(7).Price.Id == priceColumn, "Column identity");
try
{
    generated.FieldId(fields.Parcels.ByKey(7).Price);
    throw new Exception("Row selector accepted for a column");
}
catch (ArgumentException) { }
var removedVisitor = new InspectEditor();
((IEditFields)reduced.Fields).Visit(removedVisitor);
Check(!removedVisitor.Editable.Any(m => m.Id == fields.Fee.Id), "Skip excluded field");
var lines = generated.Fields.Parcels;
Check(!lines.PendingRows().Any(), "No pending rows");
lines.ByKey(8).Price.SetInput("-", _ => (false, 0m));
lines.ByKey(7).Quantity.Set(4);
Check(lines.PendingRows().Select(r => r.Key).SequenceEqual([7, 8]), "Count invalid and changed rows");
lines.Move(7, 1);
Check(lines.PendingRows().Select(r => r.Key).SequenceEqual([8, 7]), "Preserve storage order");
Check(lines.Changes().All(c => c.Operation == RowOperation.Moved) && lines.Changes().Count == 2, "Order");
lines.Remove(7);
lines.Add(new(9, 2, 3));
Check(lines.Changes().Select(c => c.Operation).SequenceEqual([RowOperation.Removed, RowOperation.Added]),
    "Survivors keep relative order");
lines.RevertAll();
Check(lines.Changes().Count == 0, "Clear row review");
var deliveries = Deliveries.StructureSchema.BeginEdit(new Deliveries([new(7, 1, new("Tokyo", "HQ", 2), 10m)]));
var orders = Deliveries.StructureFields.Orders;
var address = orders.All().ShipTo;
var column = deliveries.GroupColumn(address.Source, text => text(address.Site) ?? "Restricted");
var site = deliveries.Fields.Orders.ByKey(7).ShipTo.Site;
var canCopy = true;
var boundSite = site.Bind(() => new(EditMode.Editable, canCopy), x => x, x => (true, x));
string Summary() => column.Format(id => id == site.Id ? boundSite : null);
Check(Summary() == "HQ" && column.Format(_ => null) == "Restricted", "Current group only");
canCopy = false;
Check(Summary() == "Restricted", "No copying through group text");
canCopy = true;
site.SetInput("draft", _ => (false, ""));
Check(Summary() == "Restricted", "No invalid text in summaries");
try
{
    deliveries.GroupColumn(orders.ByKey(7).ShipTo.Source, _ => "");
    throw new Exception("Row selector used as a group column");
}
catch (ArgumentException) { }
var supply = Deliveries.StructureSchema.BeginEdit(new Deliveries([
    new(7, 1, new("A", "East", 1), 10m), new(8, 2, new("B", "West", 1), 20m),
    new(9, 1, new("C", "East", 2), 20m), new(10, 3, new("D", "West", 1), 5m)]));
int keyReads = 0;
var prices = supply.RowView(f => f.Orders, r => { keyReads++; return r.Price.Value; }, descending: true,
    filter: r => r.Price.Value >= 10m, group: r => r.ShipTo.Site.Value);
var singleOrders = supply.RowView(f => f.Orders, r => r.Quantity.Value == 1);
var snapshot = prices.Rows();
Check(keyReads == 3, "One sort key per matching row");
Check(snapshot.Select(r => r.Key).SequenceEqual([8, 9, 7]) &&
    snapshot.Sum(r => r.Fields.Price.Value * r.Fields.Quantity.Value) == 70m &&
    singleOrders.Rows().Select(r => r.Key).SequenceEqual([7, 9]) && !supply.HasChanges, "Independent typed queries");
Check(prices.Project(deliveries.Fields.Orders) == null, "Never match another session");
snapshot[0].Fields.Price.Set(8m);
Check(prices.Rows().Select(r => r.Key).SequenceEqual([9, 7]) &&
    supply.Fields.Orders.Keys().SequenceEqual([7, 8, 9, 10]), "Leaving a query preserves stored order");
supply.Fields.Orders.Move(9, 0);
snapshot[0].Fields.Quantity.Set(1);
Check(singleOrders.Rows().Select(r => r.Key).SequenceEqual([9, 7, 8]), "Update moved results by identity");
supply.Fields.Orders.Remove(8);
Reject(() => snapshot[0].Fields.Price.Set(99m));
supply.Revert();
var beforeSave = prices.Rows()[0].Fields.Price;
beforeSave.Set(25m);
Check(await supply.CommitAsync((v, _) => Task.FromResult<Deliveries?>(v)), "Save view edit");
Reject(() => beforeSave.Set(99m));
Check(prices.Rows()[0].Fields.Price.Value == 25m, "Rebind view to saved session");
static async Task CheckLifecycle(Shipment original)
{
    var session = Shipment.StructureSchema.BeginEdit(original);
    var table = session.Fields.Parcels;
    var price = table.ByKey(7).Price;
    var quantity = table.ByKey(8).Quantity;
    Check(!session.CanUndo && !session.Redo(), "History is opt-in");
    session.EnableHistory(4);
    int count = 0;
    session.Changed += (_, _) => count++;
    static EditCell Number<V>(EditField<V> field) where V : System.Numerics.INumber<V> =>
        field.Bind(() => new(EditMode.Editable), v => v.ToString()!,
            s => V.TryParse(s, null, out var v) ? (true, v) : (false, V.Zero));
    var range = new EditRange([[Number(price), Number(quantity)]]);
    Check(session.Paste(range, "11\t3") == PasteResult.Applied && count == 1, "Record a rectangle");
    Check(session.Undo() && !session.HasChanges && !session.CanUndo && count == 2, "One undo per paste");
    Check(session.Paste(range, "8\tbad") == PasteResult.Invalid && session.CanRedo && count == 2,
        "A rejected paste preserves redo");
    session.Refresh();
    Check(session.Redo() && price.Value == 11m && quantity.Value == 3 && count == 4, "Redo the rectangle");
    session.Batch(_ =>
    {
        table.Add(new(10, 9m, 1));
        table.Move(10, 0);
        table.Remove(8);
    });
    var added = table.ByKey(10).Price;
    Check(session.Undo() && table.Keys().SequenceEqual([7, 8]) && quantity.Value == 3, "Undo structural batch");
    Reject(() => added.Set(2m));
    Check(session.Redo() && table.Keys().SequenceEqual([10, 7]), "Redo structural batch");
    session.Undo();
    table.Add(new(10, 1m, 2));
    Reject(() => added.Set(2m));
    Check(!session.CanRedo && table.ByKey(10).Price.Value == 1m, "New branch cannot reuse removed identity");
    session.EnableHistory(1);
    price.Set(9m);
    price.SetInput("-", _ => (false, 0m));
    Check(session.Undo() && !session.CanUndo && price.Value == 9m && !session.HasInvalidInput, "Bounded history");
    Check(session.Redo() && price.InvalidText == "-" && price.Value == 9m, "Restore input and typed value");
    var latest = original with { Fee = 99m };
    session.ObserveExternal(latest);
    Check(session.ExternalUpdate == latest && price.InvalidText == "-", "Hold conflicting snapshot");
    price.Set(7m);
    Check(!await session.CommitConfirmedAsync((_, _) => throw new Exception("Overwrote conflict")), "Block conflict");
    Check(session.ReloadExternal() && !session.CanUndo && !session.HasChanges && session.Original == latest,
        "Explicit reload resets history");
    Reject(() => price.Set(22m));
    session.Fields.Fee.Set(10m);
    var reply = new TaskCompletionSource<IReadOnlyList<EditProblem>>();
    session.ValidateWithAsync((_, _) => reply.Task);
    var first = session.ValidateAsync();
    Check(session.AsyncState == EditCheckState.Pending &&
        !await session.CommitAsync((_, _) => throw new Exception("Saved pending")), "Pending blocks save");
    session.Fields.Parcels.Remove(8);
    reply.SetResult([new("", "obsolete")]);
    await first;
    Check(session.AsyncState == EditCheckState.Required && session.Problems.Count == 0, "Removed row");
    reply = new();
    var pending = session.ValidateAsync();
    session.Undo();
    reply.SetException(new IOException());
    await pending;
    Check(session.AsyncState == EditCheckState.Required, "Ignore an obsolete transport failure");
    reply = new();
    var obsolete = session.ValidateAsync();
    var old = reply;
    reply = new();
    reply.SetResult([new("", "duplicate")]);
    await session.ValidateAsync();
    Check(session.Problems.Single().Message == "duplicate" &&
        !await session.CommitConfirmedAsync((_, _) => throw new Exception("Saved invalid")), "Business error");
    session.Fields.Fee.Set(11m);
    Check(session.Problems.Count == 0 && session.AsyncState == EditCheckState.Required, "New input");
    session.ValidateWithAsync((_, _) => throw new IOException());
    try { await session.ValidateAsync(); throw new Exception("Missing outage"); }
    catch (IOException) { }
    Check(session.AsyncState == EditCheckState.Failed && session.Problems.Count == 0, "Transport failure");
    using var cancel = new CancellationTokenSource();
    session.ValidateWithAsync((_, _) => { cancel.Cancel(); return Task.FromResult<IReadOnlyList<EditProblem>>([]); });
    try { await session.ValidateAsync(cancel.Token); throw new Exception("Missing cancellation"); }
    catch (OperationCanceledException) { }
    Check(session.AsyncState == EditCheckState.Required, "Cancelled result");
    session.EnableValidation();
    session.ValidateWithAsync((value, _) => Task.FromResult<IReadOnlyList<EditProblem>>(
        value.Fee == 11m ? [new("", "warning", true)] : throw new Exception("Wrong candidate")));
    await session.ValidateAsync();
    Check(session.AsyncState == EditCheckState.Completed &&
        !await session.CommitAsync((_, _) => throw new Exception("Skipped warning")), "Confirm async warnings");
    Check(!await session.CommitConfirmedAsync((_, _) => Task.FromResult<Shipment?>(null)) && session.CanUndo,
        "Rejected save keeps history");
    Check(await session.CommitConfirmedAsync((v, _) => Task.FromResult<Shipment?>(v)), "Accept warning");
    old.SetResult([new("", "late")]);
    await obsolete;
    Check(!session.CanUndo && !session.CanRedo && session.Problems.Count == 0 &&
        session.AsyncState == EditCheckState.Required, "Ignore old reply after save");
    session.ValidateWithAsync(null);
    Check(session.AsyncState == EditCheckState.Disabled, "Detach validator");
    Console.WriteLine("Editing lifecycle: history, conflict, asynchronous checks");
}
await CheckLifecycle(original);
static void CheckAccessLayers(Shipment shipment)
{
    var session = Shipment.StructureSchema.BeginEdit(shipment);
    var price = session.Fields.Parcels.ByKey(7).Price;
    // Form, tab, group, row, cell. Both views retain their original bindings.
    // フォーム、タブ、グループ、行、セル。両画面とも最初のバインドを保持する。
    var levels = new EditAccess[5];
    EditAccess Policy() => levels.Aggregate((parent, child) => parent.Restrict(child));
    EditCell Bind() => price.Bind(Policy, n => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
        value => (decimal.TryParse(value, out var n), n));
    var custom = Bind();
    var other = Bind();
    var range = new EditRange([[other]]);
    var choices = Enum.GetValues<EditMode>().SelectMany(mode =>
        new[] { new EditAccess(mode, true), new EditAccess(mode, false) }).ToArray();
    void Visit(int index)
    {
        if (index < levels.Length)
        {
            foreach (var choice in choices) { levels[index] = choice; Visit(index + 1); }
            return;
        }
        bool visible = levels.All(a => a.Mode != EditMode.Hidden);
        bool focus = levels.All(a => a.Mode is EditMode.ReadOnly or EditMode.Editable);
        bool edit = levels.All(a => a.Mode == EditMode.Editable);
        bool copy = focus && levels.All(a => a.AllowCopy);
        Check(custom.Access.Focusable == focus && other.Access.Focusable == focus &&
            (custom.Text != null) == visible && (range.Copy() != null) == copy &&
            custom.Input("9") == edit && other.Text == (!visible ? null : edit ? "9" : "5") &&
            session.Paste(range, "8") == (edit ? PasteResult.Applied : PasteResult.Denied) &&
            price.Value == (edit ? 8m : 5m), "Layered access or cross-view update");
        if (edit) price.Revert();
    }
    Visit(0);
}
CheckAccessLayers(original);
static async Task CheckCatalog()
{
    var catalog = new CatalogEditor(50);
    catalog.Rename(1, "P00002");
    Check(catalog.Sku(1) == "P00001", "Renaming is opt-in");
    catalog.AllowRename = true;
    catalog.Rename(1, "p00002");
    catalog.Rename(3, "P00002");
    Check(catalog.Duplicate(1) && catalog.Duplicate(2) && catalog.Duplicate(3) &&
        !await catalog.Save() && catalog.Copy([1]) == null, "Duplicate business code");
    catalog.Rename(1, "Box");
    catalog.Rename(3, "Bag");
    Check(!catalog.Invalid && catalog.CanSave, "Repair duplicate set");
    catalog.SetUnits(1, "9");
    catalog.SetUnits(1, "-");
    Check(catalog.Total == 58 && catalog.BadUnits(1) && !await catalog.Save(), "Invalid typed quantity");
    catalog.SetUnits(1, "8");
    int next = catalog.Replace(1);
    catalog.SetUnits(1, "80");
    Check(next != 1 && catalog.Sku(next) == "Box" && catalog.Total == 50 &&
        catalog.Copy([1]) == null && catalog.Copy([next, 3]) == "Box\t1\r\nBag\t1", "New ID for reused SKU");
    Check(await catalog.Save(), "Store replacement");
    catalog.SetUnits(next, "2");
    catalog.Reset();
    Check(catalog.Total == 50 && !catalog.CanSave && catalog.Sku(next) == "Box", "Reset after save");

    var random = new Random(193);
    for (int i = 0; i < 250; i++)
    {
        int id = catalog.Ids[random.Next(catalog.Ids.Count)];
        if (i % 2 == 0) catalog.Rename(id, $"R{random.Next(100):D3}");
        else catalog.SetUnits(id, random.Next(500).ToString());
        var duplicates = catalog.Ids.GroupBy(catalog.Sku, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).SelectMany(g => g).ToHashSet();
        Check(catalog.Ids.All(k => catalog.Duplicate(k) == duplicates.Contains(k)) &&
            catalog.Total == catalog.Ids.Sum(k => int.Parse(catalog.Units(k))), "Index versus full scan");
    }
}
await CheckCatalog();
if (args.Contains("--measure-catalog"))
{
    foreach (int size in new[] { 50, 10000 })
    {
        long initial = GC.GetAllocatedBytesForCurrentThread();
        var editor = new CatalogEditor(size) { AllowRename = true };
        Console.WriteLine($"catalog rows={size} setup={GC.GetAllocatedBytesForCurrentThread() - initial} B");
        foreach (var full in new[] { false, true })
        {
            var durations = new long[31];
            var bytes = new long[31];
            for (int i = -10; i < 31; i++)
            {
                string text = (i & 1) == 0 ? "6" : "7";
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                editor.SetUnits(7, text);
                long total = full ? editor.Ids.Sum(k => (long)editor.ValidUnits(k)) : editor.Total;
                bool invalid = full ? editor.Ids.Select(editor.Sku).Distinct(StringComparer.OrdinalIgnoreCase).Count() != size : editor.Invalid;
                long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - start;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Check(total == size - 1 + int.Parse(text) && !invalid, "Measured result");
                if (i >= 0) { durations[i] = elapsed; bytes[i] = allocated; }
            }
            Console.WriteLine($"rows={size} scan={full} {durations.Order().ElementAt(15)*1000.0/System.Diagnostics.Stopwatch.Frequency:F5} ms {bytes.Order().ElementAt(15)} B");
        }
    }
}
Console.WriteLine("Editing contracts passed");

sealed class InspectEditor : IEditVisitor
{
    public string? TableId { get; private set; }
    public List<EditMember> Editable { get; } = [];
    public List<string> ReadOnly { get; } = [];
    public void Field<V>(EditMember m, EditField<V> f, bool nullable) => Editable.Add(m);
    public void Display<V>(EditMember m, Func<V> read) => ReadOnly.Add(read()?.ToString() ?? "");
    public void Group(EditMember m, IEditFields fields) => fields.Visit(this);
    public void Table<K, T, F>(EditMember m, EditRows<K, T, F> rows, bool scalarRows) where K : notnull where F : IEditFields
    {
        TableId = m.Id;
        foreach (var k in rows.Keys()) rows.ByKey(k).Visit(this);
    }
}

internal static class ValidationBaseline
{
    public static async Task Run()
    {
        var original = new Shipment(new(10, 20), [], 0, null);
        var edit = Shipment.StructureSchema.BeginEdit(original, validation: false);
        int saves = 0, notifications = 0, validations = 0;
        edit.Changed += (_, _) => notifications++;
        edit.ValidateWith(f =>
        {
            validations++;
            return [f.Window.Start.Problem("check") with { Warning = true }];
        });
        Task<Shipment?> Save(Shipment value, CancellationToken token)
        {
            saves++;
            return Task.FromResult<Shipment?>(value);
        }
        edit.Fields.Window.Start.Set(30);
        // A session with validation disabled retains its original behavior.
        // 宣言的検証を有効にしない場合は既存動作を保つ。
        try
        {
            await edit.CommitAsync(Save);
            throw new Exception("Expected constructor rejection");
        }
        catch (ArgumentOutOfRangeException e) when (e.ParamName == "start") { }
        if (saves != 0 || validations != 0 || edit.IsSaving || edit.Original != original ||
            edit.Fields.Window.Start.Value != 30) throw new Exception("Failed build lost draft");
        int before = notifications;
        edit.Batch(f => f.Window.End.Set(40));
        if (notifications != before + 1 || await edit.CommitAsync(Save) || saves != 0 ||
            !await edit.CommitConfirmedAsync(Save) || saves != 1 || edit.Original.Window.End != 40)
            throw new Exception("Warning or notification contract changed");
    }
}
