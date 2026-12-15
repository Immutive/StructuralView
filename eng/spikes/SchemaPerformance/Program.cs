using System.Globalization;
using System.Reflection;
using System.Runtime;
using System.Runtime.InteropServices;
using Immutive.StructuralView;

if (args is not ([] or ["--check"])) throw new ArgumentException("引数は --check のみ指定できます。");
bool checkOnly = args.Length != 0;
CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
var sdk = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "SDK");
var version = typeof(StructureSchema).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!;
Console.WriteLine($"# {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}, CPU={Environment.ProcessorCount}, " +
    $"ServerGC={GCSettings.IsServerGC}, SDK={sdk.Value}, Runtime={Environment.Version}, StructuralView={version.InformationalVersion}");
Console.WriteLine("changed\tmethod\tcase\titerations\tmedian_us\tmin_us\tmax_us\ttime_ratio\tB/op\talloc_ratio\tkeys\tprices\tquantities\tcosts");

var calls = new Calls();
var full = calls.Define(true);
var lines = full.Repeat<Line>(nameof(Order.Lines));
var price = lines.Element.Field<decimal>(nameof(Line.UnitPrice));
var quantity = lines.Element.Field<int>(nameof(Line.Quantity));
StructureSchema<Order> Select() => full.Select(lines.All().Get(price), lines.All().Get(quantity));
Scenario[] cases =
[
    new("full", full, true),
    new("minimal", calls.Define(false), false),
    new("select", Select(), false)
];

Measure.Group(checkOnly, calls, "-", "define",
    new("full", () => calls.Define(true).Id.Length), new("minimal", () => calls.Define(false).Id.Length));
Measure.Group(checkOnly, calls, "-", "scope", new Measure("select", () => Select().IsSelected ? 1 : 0));
Check(calls.Keys + calls.Prices + calls.Quantities + calls.Costs == 0, "定義中の評価");

foreach (int changed in new[] { 8, Input.Size })
{
    var input = new Input(changed);
    var held = new Dictionary<Scenario, StructureComparison>();
    foreach (var scenario in cases)
    {
        calls.Reset();
        var comparison = scenario.Compare(input);
        var found = comparison.Changes.Select(c =>
        {
            Check(c.Kind == StructureChangeKind.Modified && c.Path is [{ MemberId: nameof(Order.Lines) }, { Key: int }, _],
                $"{scenario.Name} 変更の種類・位置");
            return ((int)c.Path[1].Key!, c.Path[2].MemberId!, c.Before!.Value!, c.After!.Value!);
        }).ToArray();
        var expected = new List<(int, string, object, object)>();
        foreach (var (a, b) in input.Before.Lines.Zip(input.After.Lines))
        {
            if (scenario.Cost && a.Cost != b.Cost) expected.Add((b.Id, nameof(Line.Cost), a.Cost, b.Cost));
            if (a.Quantity != b.Quantity) expected.Add((b.Id, nameof(Line.Quantity), a.Quantity, b.Quantity));
            if (a.UnitPrice != b.UnitPrice) expected.Add((b.Id, nameof(Line.UnitPrice), a.UnitPrice, b.UnitPrice));
        }
        Check(found.Length == changed * (scenario.Cost ? 3 : 2) && expected.SequenceEqual(found), $"{scenario.Name} 差分");
        scenario.CheckCalls(calls);
        calls.Reset();
        Check(comparison.Changes.Count() == found.Length && calls.Keys + calls.Prices + calls.Quantities + calls.Costs == 0,
            $"{scenario.Name} 再列挙");
        held.Add(scenario, comparison);
    }
    void MeasureCases(string method, Func<Scenario, int> operation) =>
        Measure.Group(checkOnly, calls, changed.ToString(), method, cases.Select(s => new Measure(s.Name, () => operation(s))).ToArray());
    MeasureCases("compare", s => s.Compare(input).Changes.Count());
    MeasureCases("recount", s => held[s].Changes.Count());
}

static void Check(bool ok, string operation)
{
    if (!ok) throw new InvalidOperationException($"{operation} の結果が一致しません。");
}

internal sealed record Scenario(string Name, StructureSchema<Order> Schema, bool Cost)
{
    internal StructureComparison Compare(Input input) => Schema.Compare(input.Before, input.After);

    internal void CheckCalls(Calls calls)
    {
        const int total = Input.Size * 2;
        if (calls.Keys != total || calls.Prices != total || calls.Quantities != total || calls.Costs != (Cost ? total : 0))
            throw new InvalidOperationException($"{Name} の取得回数が一致しません。{calls}");
    }
}
