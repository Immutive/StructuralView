using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using Immutive.StructuralView;

// Measures public operations on this build only. Never put a timing threshold in a correctness test.
internal static class Measurements
{
    private static int reads, keys, sink;
    private static int Price(Address a) { reads++; return a.Zone * 100; }
    private static int Amount(Part p) { reads++; return p.Quantity * 100; }
    private static int Key(Part p) { keys++; return p.Id; }

    internal static void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine($"# .NET {Environment.Version}  ServerGC={GCSettings.IsServerGC}  13 samples");
        Console.WriteLine("operation\tus/op\tB/op\tscalars\tkeys");
        foreach (bool shared in new[] { false, true }) Addresses(shared);
        foreach (bool shared in new[] { false, true }) Parts(shared, 1);
        Parts(false, 37);
        GC.KeepAlive(sink);
    }

    private static void Addresses(bool shared)
    {
        static StructureSchema<Address> AddressSchema() =>
            StructureSchema.Define<Address>("address", b => b.Scalar("Zone", a => a.Zone));
        var common = AddressSchema();
        var separate = AddressSchema();
        var source = StructureSchema.Define<Order>("order", b =>
        {
            b.Group("Shipping", o => o.Shipping, common);
            b.Group("Billing", o => o.Billing, common);
            b.Group("Registered", o => o.Registered, separate);
        });
        StructureSchema<Order> Add() => shared
            ? source.ExtendShared(common, "pricing", "Cost", Price, out _)
            : source.ExtendAll("pricing", "Cost", (Address a) => Price(a), out _);
        string name = shared ? "shared" : "type";
        Measure(name + "/extend", () => { GC.KeepAlive(Add()); return 1; }, 1, 0, 0);
        var quote = Add();
        string[] ids = shared ? ["Shipping", "Billing"] : ["Shipping", "Billing", "Registered"];
        var selected = quote.Select([.. ids.Select(id => quote.GetField<int>(id, "Cost"))]);
        Evaluate(name, selected, new(new(1), new(2), new(3)), new(new(2), new(3), new(4)),
            ids.Length, ids.Length, 0);
        if (shared) return;
        var shipping = source.GetGroup<Address>("Shipping");
        StructureField<Order, int> fee = null!;
        StructureSchema<Order> Ship() => source.Extend(shipping, "pricing",
            b => fee = b.Scalar("Cost", o => Price(o.Shipping)));
        var before = new Order(new(1), new(2), new(3));
        Measure("shipping/extend", () => { GC.KeepAlive(Ship()); return 1; }, 1, 0, 0);
        Measure("shipping/cold", () => (int)Ship().Select(fee).Read(before).Values.Single().Value!, 100, 1, 0);
        Evaluate("shipping", Ship().Select(fee), before, new(new(2), new(3), new(4)), 1, 1, 0);
    }

    private static void Parts(bool shared, int stride)
    {
        var source = StructureSchema.Define<Part>("parts", b =>
        {
            b.Scalar("Id", p => p.Id);
            b.Scalar("Quantity", p => p.Quantity);
            b.RepeatSelf("Children", p => p.Children, Key);
        });
        StructureSchema<Part> Add(out StructureAddedField<Part, int> field) => shared
            ? source.ExtendShared(source, "pricing", "Cost", Amount, out field)
            : source.ExtendAll("pricing", "Cost", (Part p) => Amount(p), out field);
        string name = stride != 1 ? "sparse" : shared ? "recursive-shared" : "recursive-type";
        if (stride == 1) Measure(name + "/extend", () => { GC.KeepAlive(Add(out _)); return 1; }, 1, 0, 0);
        var quote = Add(out var cost);
        var children = source.GetRepeat<Part>("Children");
        var grandchildren = children.ByKey(2).Repeat(children.Element.GetRepeat<Part>("Children"));
        Part Input(bool changed) => new(1, -10,
            [new(2, -20, [.. Enumerable.Range(0, 256).Select(i =>
                new Part(3 + i * stride, i + 1 + (changed && i % 16 == 0 ? 1 : 0), []))]),
             new(300, -30, [new(301, -40, [])])]);
        var before = Input(false);
        var after = Input(true);
        Evaluate(name + "/one256", quote.Select(grandchildren.ByKey(3).Get(cost)), before, after, 1, 1, 258);
        Evaluate(name + "/all256", quote.Select(grandchildren.All().Get(cost)), before, after, 256, 16, 258);
        if (shared || stride != 1) return;
        var level = children.All().Repeat(children.Element.GetRepeat<Part>("Children"));
        StructureField<Part, int> amount = null!;
        StructureSchema<Part> AddLevel() => source.Extend(level, "pricing", b => amount = b.Scalar("Cost", Amount));
        Measure("grandchildren/extend", () => { GC.KeepAlive(AddLevel()); return 1; }, 1, 0, 0);
        Measure("grandchildren/cold", () =>
            (int)AddLevel().Select(grandchildren.ByKey(3).Get(amount)).Read(before).Values.Single().Value!, 100, 1, 258);
        var placed = AddLevel();
        Evaluate("grandchildren/one256", placed.Select(grandchildren.ByKey(3).Get(amount)), before, after, 1, 1, 258);
        Evaluate("grandchildren/all256", placed.Select(grandchildren.All().Get(amount)), before, after, 256, 16, 258);
    }

    private static void Evaluate<T>(string name, StructureSchema<T> selected, T before, T after,
        int n, int changes, int keyCount)
    {
        Measure(name + "/read", () =>
        {
            int total = 0;
            foreach (var item in selected.Read(before).Values) total += (int)item.Value!;
            return total;
        }, n * (n + 1) * 50, n, keyCount);
        Measure(name + "/changes", () => selected.Compare(before, after).Changes.Count(), changes, 2 * n, 2 * keyCount);
        Measure(name + "/delta", () =>
        {
            int delta = 0;
            foreach (var item in selected.Compare(before, after).Changes)
                delta += (int)item.After!.Value! - (int)item.Before!.Value!;
            return delta;
        }, 100 * changes, 2 * n, 2 * keyCount);
    }

    private static void Measure(string name, Func<int> run, int expected, int expectedReads, int expectedKeys)
    {
        reads = keys = 0;
        if (run() != expected || reads != expectedReads || keys != expectedKeys) throw new Exception(name);
        var warmup = Stopwatch.StartNew();
        do { sink ^= run(); } while (warmup.ElapsedMilliseconds < 500);
        int count = 4;
        while (count < 65536 && Sample().Time * count < 18000) count *= 2;
        var samples = Enumerable.Range(0, 13).Select(i => Sample()).ToArray();
        var time = samples.Select(x => x.Time).Order().ElementAt(6);
        var bytes = samples.Select(x => x.Bytes).Order().ElementAt(6);
        Console.WriteLine($"{name}\t{time:F3}\t{bytes:F0}\t{expectedReads}\t{expectedKeys}");

        (double Time, double Bytes) Sample()
        {
            int check = 0;
            long startBytes = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < count; i++) check += run();
            double duration = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - startBytes;
            sink ^= check;
            return (duration / count, (double)allocated / count);
        }
    }
}
