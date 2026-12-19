using Immutive.StructuralView.Editing;
using EditingDomain;
using Immutive.StructuralView;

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

await ValidationBaseline.Run();
await DeclaredValidation.Run();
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
        var edit = Shipment.StructureSchema.BeginEdit(original);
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
        // A session without opt-in retains its original behavior.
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
