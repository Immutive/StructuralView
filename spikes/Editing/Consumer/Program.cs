using Immutive.StructuralView.Editing;
using OrderExample;

static void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
}
static void Reject(Action action)
{
    try { action(); }
    catch (InvalidOperationException) { return; }
    throw new Exception("Stale operation accepted");
}
static void Set(Row row, string column, string value) =>
    Check(((Cell)row.Cells.Single(c => c.Id == column)).TrySet!(value), "Input rejected");

Check(typeof(Order).Assembly != typeof(Program).Assembly, "Separate consumer");
var order = new Order(new(100m), [new(7, 5m, 1), new(8, 10m, 2)]);
var draft = new OrderDraft(order);
Table Select(int id) => new TableView<Line>().Select(draft.Lines(), x => x.Id == id, null, false, null);
var first = Select(7);
var second = Select(8);
second.At(0).Move(0);
Reject(() => Set(first.At(0), nameof(Line.Quantity), "9"));
Check(draft.Build().Lines.All(x => x.Quantity == (x.Id == 7 ? 1 : 2)), "Wrong target");
draft.Reset();
draft.Add(new(9, 4m, 1));
var added = Select(9);
var old = added.At(0);
old.Remove();
draft.Add(new(9, 8m, 1));
Reject(() => Set(added.At(0), nameof(Line.Quantity), "3"));
Reject(old.Remove);
Check(draft.Build().Lines.Last() == new Line(9, 8m, 1), "Reused key");
draft.Reset();
Reject(() => added.At(0));
var row = Select(7).At(0);
Set(row, nameof(Line.UnitPrice), "5.00");
Check(ReferenceEquals(order, draft.Build()), "Equivalent edit");
Set(row, nameof(Line.Quantity), "3");
var line = draft.Build().Lines[0];
Check(line.Quantity == 3 && decimal.GetBits(line.UnitPrice).SequenceEqual(decimal.GetBits(5m)), "Mixed edit");
Console.WriteLine("Separate consumer, stale views, equivalent and mixed edits passed.");

// Managed allocations of the selection and sum only, excluding Blazor and DOM work.
foreach (int count in new[] { 50, 10000 })
{
    var data = new OrderDraft(new Order(new(0), Enumerable.Range(1, count).Select(i => new Line(i, 5m, 1)).ToArray()));
    var view = new TableView<Line>();
    foreach (var mode in new[] { "table", "linked", "grouped" })
    {
        var bytes = new long[30];
        for (int i = -5; i < bytes.Length; ++i)
        {
            var value = 1 + (i + 5) % 4;
            Set(data.Lines().At(0), nameof(Line.UnitPrice), value.ToString());
            long start = GC.GetAllocatedBytesForCurrentThread();
            var table = data.Lines();
            if (mode != "table")
            {
                var result = view.Select(table, x => x.Id > 0, mode == "grouped" ? x => x.Id : null,
                    false, mode == "grouped" ? x => x.UnitPrice.ToString() : null);
                Check(result.Count == count && view.Items.Sum(x => x.Subtotal) == 5m * (count - 1) + value,
                    "Stale total");
            }
            if (i >= 0) bytes[i] = GC.GetAllocatedBytesForCurrentThread() - start;
        }
        Array.Sort(bytes);
        Console.WriteLine($"LINK rows={count} mode={mode} selection_alloc_median_B={(bytes[14]+bytes[15])/2}");
    }
}
