using System.Globalization;
using System.Reflection;
using System.Runtime;
using System.Runtime.InteropServices;
using Immutive.StructuralView;

const int Size = 512;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
var standard = new Input(Size, Pattern.Sparse, keyed: true);
if (args is ["--startup", "generated" or "reflection"])
{
    Startup.Child(args[1] == "generated", standard);
    return 0;
}
if (args is not ([] or ["--verify"] or ["--display"]))
    throw new ArgumentException("引数は --verify または --display を指定できます。");

var run = new Measurements(args is ["--verify"]);
var sdk = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "SDK");
var version = typeof(StructureSchema).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!;
Console.WriteLine($"# {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}, CPU={Environment.ProcessorCount}, " +
    $"ServerGC={GCSettings.IsServerGC}, SDK={sdk.Value}, Runtime={Environment.Version}, StructuralView={version.InformationalVersion}");
Console.WriteLine($"# N={Size}, ウォームアップ 3 回と反復数調整、7 標本" +
    (args is ["--display"] ? "、表示済みの比較を使用" : "、初回は別プロセスで 3 標本"));
Console.WriteLine("case\tmethod\titerations\tmedian_us\tmin_us\tmax_us\ttime_ratio\tB/op\talloc_ratio\tlive_B\tkeys\tprices\tquantities\tequals");

if (args is ["--display"])
{
    Display.Measure(run, standard);
    return run.Finish();
}

Startup.Compare(run, standard);
foreach (bool keyed in new[] { false, true })
{
    foreach (bool selected in new[] { false, true })
    {
        var calls = new Counters();
        var schema = calls.Define(keyed, selected);
        foreach (var pattern in Enum.GetValues<Pattern>())
        {
            var scenario = new Scenario(schema, calls, keyed, selected, pattern);
            foreach (int size in new[] { 0, 1, 2, 63, 64, 65, 255, 256, 257, Size })
            {
                var input = new Input(size, pattern, keyed);
                var held = scenario.Validate(input);
                if (size == Size) scenario.Measure(run, input, held);
            }
        }
    }
}
return run.Finish();
