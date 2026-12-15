using System.Diagnostics;
using Immutive.StructuralView;
#if CALC
using Input = Immutive.StructuralView.StructureCalculationInput<Line, decimal>;
#endif
var direct = StructureSchema.Define<Line>("line", b =>
{
    b.Scalar("UnitPrice", Line.GetPrice);
    b.Scalar("Quantity", x => x.Quantity);
    b.Scalar("Total", x => Line.GetPrice(x) * x.Quantity, contract: new(calculationId: "total/v1"));
    b.Scalar("Tax", x => Line.GetPrice(x) * x.Quantity * 0.1m, contract: new(calculationId: "tax/v1"));
});
var wrapped = StructureSchema.Define<PricedLine>("line", b =>
{
    b.Scalar("UnitPrice", x => x.Price.Value);
    b.Scalar("Quantity", x => x.Item.Quantity);
    b.Scalar("Total", x => x.Price.Value * x.Item.Quantity, contract: new(calculationId: "total/v1"));
    b.Scalar("Tax", x => x.Price.Value * x.Item.Quantity * 0.1m, contract: new(calculationId: "tax/v1"));
});
#if CALC
var basic = StructureSchema.Define<Line>("line", b =>
{
    b.Scalar("UnitPrice", Line.GetPrice);
    b.Scalar("Quantity", x => x.Quantity);
});
var price = Input.From(basic.GetField<decimal>("UnitPrice"), x => x);
var qty = Input.From(basic.GetField<int>("Quantity"), x => x);
var computed = basic.WithCalculation("Total", new(calculationId: "total/v1"), v => v[0] * v[1], price, qty)
                  .WithCalculation("Tax", new(calculationId: "tax/v1"), v => v[0] * v[1] * 0.1m, price, qty);
#endif
var before = Enumerable.Range(0, 512).Select(i => new Line(i, 100m, 2)).ToArray();
var after = before.Select(x => x with { Price = x.Id % 64 == 0 ? 110m : 100m }).ToArray();
var all = before.Select(x => x with { Price = 110m }).ToArray();
var cases = new List<(string Name, Func<decimal> Run, int It, int Calls, decimal Value)>();
Add("Scalar", direct, direct, x => x, x => x.Id, 3);
Add("Lazy", wrapped.MapSource<Line>(x => new PricedLine(x)), wrapped, lines => Array.ConvertAll(lines, x => new PricedLine(x)), x => x.Item.Id, 1);
#if CALC
Add("Shared", computed, computed, x => x, x => x.Id, 1);
#endif
void Add<T>(string name, StructureSchema<Line> single, StructureSchema<T> row, Func<Line[], IReadOnlyList<T>> read, Func<T, int> key, int calls)
{
    var selected = single.Select(single.GetField<decimal>("UnitPrice"), single.GetField<decimal>("Total"), single.GetField<decimal>("Tax"));
    cases.Add((name + "/read", () => selected.Read(before[0]).Values.Sum(v => (decimal)v.Value!), 1024, calls, 320m));
    var batch = StructureSchema.Define<Line[]>("batch", b => b.Repeat("rows", read, key, row));
    var rows = batch.GetRepeat<T>("rows");
    var fields = new[] { "UnitPrice", "Total", "Tax" }.Select(n => row.GetField<decimal>(n)).ToArray();
    var each = batch.Select(fields.Select(f => rows.All().Get(f)).ToArray());
    var one = batch.Select(fields.Select(f => rows.ByKey(0).Get(f)).ToArray());
    cases.Add((name + "/bykey", () => one.Compare(before, after).Changes.Count(), 16, 2 * calls, 3));
    cases.Add((name + "/sparse", () => each.Compare(before, after).Changes.Count(), 3, 1024 * calls, 24));
    cases.Add((name + "/all", () => each.Compare(before, all).Changes.Count(), 2, 1024 * calls, 1536));
}
Console.WriteLine(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
var results = cases.ToDictionary(c => c.Name, c => (bytes: new List<double>(), times: new List<double>()));
for (int round = -3; round < 9; round++) foreach (var c in (round % 2 == 0 ? cases.AsEnumerable() : cases.AsEnumerable().Reverse()))
{
    Line.Reads = 0;
    decimal value = 0;
    var allocated = GC.GetAllocatedBytesForCurrentThread();
    var start = Stopwatch.GetTimestamp();
    for (int i = 0; i < c.It; i++) value += c.Run();
    var elapsed = Stopwatch.GetElapsedTime(start);
    var count = GC.GetAllocatedBytesForCurrentThread() - allocated;
    if (c.Calls * c.It != Line.Reads || value != c.Value * c.It) throw new Exception($"{c.Name} value={value / c.It} reads={Line.Reads / c.It} expected={c.Calls}");
    if (round >= 0)
    {
        results[c.Name].bytes.Add((double)count / c.It);
        results[c.Name].times.Add(elapsed.TotalMicroseconds / c.It);
    }
}
foreach (var c in cases.OrderBy(x => x.Name.Split('/')[1]))
{
    var r = results[c.Name];
    Console.WriteLine($"{c.Name,-20} reads={c.Calls,5} B={r.bytes.Order().ElementAt(4),11:N0} us={r.times.Order().ElementAt(4),10:F3}");
}
sealed record Line(int Id, decimal Price, int Quantity)
{
    public static int Reads;
    public static decimal GetPrice(Line x) { Reads++; return x.Price; }
}
sealed class PricedLine(Line item)
{
    public Line Item { get; } = item;
    public Lazy<decimal> Price { get; } = new(() => Line.GetPrice(item));
}
