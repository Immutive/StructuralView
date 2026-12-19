using System.Diagnostics;
using System.Globalization;
using Immutive.StructuralView;
using Immutive.StructuralView.Editing;
using OrderExample;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["--display"] or ["--full"])
{
    DisplayBench.Run(args[0] == "--full");
    return;
}
if (typeof(Cursor).Assembly == typeof(Order).Assembly ||
    typeof(Cursor).Assembly.GetName().Name != "Immutive.StructuralView.Editing")
    throw new InvalidOperationException("Expected an external editing assembly");

var before = new Order(new(1200m), Enumerable.Range(1, 10_000).Select(i => new Line(i, 100m, 1)).ToArray());
Console.WriteLine($"Runtime {Environment.Version}, {Environment.OSVersion}, {Environment.ProcessorCount} CPUs");
Console.WriteLine("P5 count method stage median_us median_allocated_bytes");
foreach (int count in new[] { 0, 1, 100 })
{
    int[] keys = Enumerable.Range(0, count).Select(i => 1 + i * 97).ToArray();
    var samples = new Dictionary<string, List<(double Time, long Bytes)>>();
    for (int trial = -3; trial < 11; trial++)
    {
        Order? manual = null, generated = null;
        if (trial % 2 == 0) { Manual(); Generated(); }
        else { Generated(); Manual(); }
        if (before.Lines[0].Quantity != 1 || !manual!.Lines.SequenceEqual(generated!.Lines) ||
            !ReferenceEquals(generated.Lines[^1], before.Lines[^1]) ||
            generated.Lines.Count(l => l.Quantity == 2) != count)
            throw new InvalidOperationException("Unequal edits");

        void Manual()
        {
            // Reproduce App.razor.cs Replace, including one array per individual update.
            // 手書き版と同じく入力ごとに配列を置き換える。DOM 操作は両方とも含めない。
            var current = Measure("manual start", () => before);
            manual = Measure("manual input", () =>
            {
                foreach (var key in keys)
                {
                    var line = before.Lines[key - 1] with { Quantity = 2 };
                    current = current with { Lines = current.Lines.Select(item => item.Id == line.Id ? line : item).ToArray() };
                }
                return current;
            });
            Compare("manual", manual);
        }

        void Generated()
        {
            var session = Measure("generated start", () => Order.StructureSchema.BeginEdit(before));
            Measure("generated input", () =>
            {
                var lines = session.Fields.Lines;
                foreach (var key in keys) lines.ByKey(key).Quantity.Set(2);
                return session;
            });
            generated = Measure("generated build", () =>
                session.TryBuild(out var value, out _) ? value : throw new InvalidOperationException());
            Compare("generated", generated);
        }

        void Compare(string method, Order after)
        {
            var changes = Measure(method + " compare", () => Order.StructureSchema.Compare(before, after).Changes.Count());
            if (changes != count * 2) throw new InvalidOperationException($"Expected quantity + subtotal; got {changes}");
        }

        T Measure<T>(string stage, Func<T> action)
        {
            long start = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            T result = action();
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var us = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            if (trial >= 0)
            {
                if (!samples.TryGetValue(stage, out var list)) samples.Add(stage, list = new());
                list.Add((us, bytes));
            }
            return result;
        }
    }
    foreach (var (stage, list) in samples)
        Console.WriteLine($"P5 {count} {stage} {list.Select(x => x.Time).Order().ElementAt(5):F2} {list.Select(x => x.Bytes).Order().ElementAt(5)}");
}
