using System.Runtime.CompilerServices;
using Immutive.StructuralView;

const int size = 4096;
var before = new Order(Enumerable.Range(0, size).ToArray());
var after = new Order(Enumerable.Range(0, size).Select(n => n + 1).ToArray());
Console.WriteLine($"Runtime={Environment.Version}, DynamicCode={RuntimeFeature.IsDynamicCodeSupported}");
Console.WriteLine("mode\tinit\tvisit-values\tvisit-all\tvisit-first\tchanges\thas-changes");
var generated = Measure("generated", () => Order.StructureView);
var position = Order.StructureFields.Discounts.ByIndex(1);
var saved = generated.Select(position).SaveSelection();
var manual = Measure("explicit", () => StructureView.Define<Order>("orders",
    b => b.RepeatValues<int[], int>("Discounts", o => o.Discounts)));
Check(manual);
#if !PUBLISH_AOT
Check(Measure("reflection", () => StructureView.From<Order>("orders")));
#endif

void Check(StructureView<Order> view)
{
    var modified = view.RestoreSelection(saved).Compare(before, after).Changes.Single();
    if (modified.Path.ToString() != "$.Discounts[1]" || !Equals(modified.Before?.Value, 1) || !Equals(modified.After?.Value, 2))
        throw new InvalidOperationException("Saved selection does not identify the same element.");
}

StructureView<Order> Measure(string mode, Func<StructureView<Order>> create)
{
    var start = GC.GetAllocatedBytesForCurrentThread();
    var view = create();
    var init = GC.GetAllocatedBytesForCurrentThread() - start;
    var values = Allocated(() =>
    {
        var sink = new Counter();
        return view.VisitValues(after, ref sink) && sink.Count == size;
    });
    var all = Allocated(() => Visit(stop: false));
    var first = Allocated(() => Visit(stop: true));
    var changes = Allocated(() => view.Compare(before, after).Changes.Count() == size);
    var any = Allocated(() => view.Compare(before, after).HasChanges);
    Console.WriteLine($"{mode}\t{init}\t{values}\t{all}\t{first}\t{changes}\t{any}");
    return view;

    bool Visit(bool stop)
    {
        var sink = new Counter { Stop = stop };
        return view.VisitChanges(before, after, ref sink) == !stop && sink.Count == (stop ? 1 : size);
    }
}

static long Allocated(Func<bool> check)
{
    const int count = 12;
    for (var i = 0; i < 4; i++)
        if (!check()) throw new InvalidOperationException("Unexpected result.");
    var start = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < count; i++)
        if (!check()) throw new InvalidOperationException("Unexpected result.");
    return (GC.GetAllocatedBytesForCurrentThread() - start) / count;
}

[GenerateStructureView("orders")]
internal sealed record Order(int[] Discounts);

internal struct Counter : IStructureValueVisitor, IStructureChangeVisitor
{
    internal int Count;
    internal bool Stop;
    public bool Value<T>(in StructureVisitPath path, T value)
    {
        if (typeof(T) != typeof(int)) throw new InvalidOperationException();
        Count++;
        return !Stop;
    }
    public bool Modified<T>(in StructureVisitPath path, T before, T after) => Value(in path, after);
    public bool Structural(StructureChange change) => throw new InvalidOperationException();
}
