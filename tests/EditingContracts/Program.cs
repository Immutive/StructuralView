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
Console.WriteLine("Editing contracts passed");
