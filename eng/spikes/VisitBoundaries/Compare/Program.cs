using System.Diagnostics;
using System.Globalization;
using System.Runtime.Loader;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length != 3 || args[0] is not ("check" or "time" or "isolate"))
    throw new ArgumentException("check|time|isolate <first folder> <second folder>");

var versions = args[1..].Select(dir =>
{
    var context = new AssemblyLoadContext(dir);
    context.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(dir, "StructuralView.dll")));
    var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(Path.Combine(dir, "Probe.dll")));
    var orders = assembly.GetType("Orders", throwOnError: true)!;
    bool tracked = (bool)orders.GetProperty("Tracked")!.GetValue(null)!;
    if (tracked != (args[0] == "check")) throw new InvalidOperationException("CountReads");
    return (
        Bind: orders.GetMethod("Bind")!.CreateDelegate<Func<string, bool, bool, Func<int>>>(),
        Verify: orders.GetMethod("Verify")!.CreateDelegate<Func<string, bool, bool, string>>()
    );
}).ToArray();

foreach (var scenario in new[] { "position", "key", "custom", "select", "extend", "null" })
foreach (bool changes in new[] { false, true })
foreach (bool first in new[] { false, true })
{
    bool isolate = args[0] == "isolate";
    if (isolate && (first || !changes || (scenario != "custom" && scenario != "extend"))) continue;
    var label = scenario + (changes ? "/changes" : "/values") + (first ? "-first" : "");
    if (args[0] == "check")
    {
        string a = versions[0].Verify(scenario, changes, first);
        string b = versions[1].Verify(scenario, changes, first);
        if (a != b || a.EndsWith("\t0\t0\t0", StringComparison.Ordinal))
            throw new InvalidOperationException($"{label} {a} vs {b}");
        Console.WriteLine($"{label}\t{a}");
        continue;
    }

    var actions = versions.Select(v => v.Bind(scenario, changes, first)).ToArray();
    foreach (var action in actions) Measure(action, 5);
    int reps = 1;
    while (!isolate && reps < 32768)
    {
        var samples = actions.Select(f => Measure(f, reps)).ToArray();
        if (samples.Min(t => t.Time) * reps >= 10_000 || samples.Max(t => t.Bytes) * reps >= 64_000_000)
            break;
        reps *= 2;
    }

    for (int i = 0; i < 17; ++i)
    {
        // 追加の調査では両版を 1 回ずつ同じ区間で測り、GC が起きた標本は採用しない。
        if (isolate && !GC.TryStartNoGCRegion(192L << 20)) throw new InvalidOperationException("NoGCRegion");
        try
        {
            for (int j = 0; j < 2; ++j)
            {
                int side = (i + j) % 2;
                var (time, bytes) = Measure(actions[side], reps);
                Console.WriteLine($"{label}\t{i}\t{side}\t{reps}\t{time:F5}\t{bytes:F1}");
            }
        }
        finally { if (isolate) GC.EndNoGCRegion(); }
    }
}

static (double Time, double Bytes) Measure(Func<int> action, int reps)
{
    long start = GC.GetAllocatedBytesForCurrentThread();
    long stamp = Stopwatch.GetTimestamp();
    for (int i = 0; i < reps; ++i) action();
    long ticks = Stopwatch.GetTimestamp() - stamp;
    long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
    return (ticks * 1e6 / Stopwatch.Frequency / reps, (double)bytes / reps);
}
