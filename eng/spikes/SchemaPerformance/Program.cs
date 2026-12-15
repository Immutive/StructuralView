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
if (!checkOnly) Console.WriteLine("changed\tmethod\tcase\titerations\tmedian_us\tmin_us\tmax_us\ttime_ratio\tB/op\talloc_ratio\tkeys\tprices\tquantities\tcosts\tgen2");

var calls = new Calls();
var full = calls.Define(true);
var lines = full.Repeat<Line>(nameof(Order.Lines));
var price = lines.Element.Field<decimal>(nameof(Line.UnitPrice));
var quantity = lines.Element.Field<int>(nameof(Line.Quantity));
var cost = lines.Element.Field<decimal>(nameof(Line.Cost));
StructureSchema<Order> Select() => full.Select(lines.All().Get(price), lines.All().Get(quantity));
StructureSchema<Order> Without() => full.Transform(lines, line => line.Without(cost));
var without = Without();
Scenario[] cases =
[
    new("full", full, true),
    new("minimal", calls.Define(false), false),
    new("select", Select(), false),
    new("without", without, false),
    new("hidden", full, true, nameof(Line.Cost)),
    new("without-hidden", without, false, nameof(Line.Quantity))
];

// 定義だけを構築する。明細の作成とスタイルの設定は測定に含めない。
calls.Require(0, 0, 0, "定義中の評価");
if (!checkOnly)
{
    Measure.Group(calls, "-", "define",
        new("full", () => calls.Define(true).Id.Length), new("minimal", () => calls.Define(false).Id.Length));
    Measure.Group(calls, "-", "scope",
        new("select", () => Select().Id.Length), new("without", () => Without().Id.Length));
}

foreach (int changed in new[] { 8, Input.Size })
{
    var input = new Input(changed);
    var jobs = cases.Select(s => new Workload(s, input, s.Validate(input, calls, changed))).ToArray();
    if (checkOnly) continue;
    void Run(string method, Func<Workload, int> operation) =>
        Measure.Group(calls, changed.ToString(), method,
            jobs.Select(job => new Measure(job.Case.Name, () => operation(job))).ToArray());

    Run("compare", job => job.Compare().Changes.Count());
    Run("compare-display", job => Visible(job.Compare().ForDisplay(job.Case.Style)));
    Run("read-display", job => job.Case.Schema.Read(input.After).ForDisplay(job.Case.Style).Root!.Children.Count);
    Run("recount", job => job.Held.Changes.Count());
    Run("redisplay", job => Visible(job.Held.ForDisplay(job.Case.Style)));
}

static int Visible(StructureDisplayComparison display) => display.ChangeCount - display.HiddenChangeCount;

internal sealed record Workload(Scenario Case, Input Input, StructureComparison Held)
{
    internal StructureComparison Compare() => Case.Schema.Compare(Input.Before, Input.After);
}
