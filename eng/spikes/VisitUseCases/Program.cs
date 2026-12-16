using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Immutive.StructuralView;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
bool checkOnly = args.Contains("--check");
var before = Dispatch.Create(false);
var after = Dispatch.Create(true);
Console.WriteLine($"# {RuntimeInformation.FrameworkDescription} {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture} CPU={Environment.ProcessorCount}");
Console.WriteLine("scope\tkind\trange\tmethod\tcount\tsum\tkeys\tconditions\tpackages\tquantities\tmedian_us\tB/op");
foreach (var scope in Enum.GetValues<Scope>())
foreach (var changes in new[] { false, true })
foreach (var first in new[] { false, true })
{
    var expected = Expected(scope, changes);
    if (first) expected = expected.Take(1);
    var events = expected.ToArray();
    var total = new Total(events.Length, events.Sum(x => x.After.Units - (x.Before?.Units ?? 0)));
    var reads = new Reads();
    var operations = Cases(Dispatch.Schema(scope, reads), changes, first);
    // 最初の変更は最初の出荷の二つ目の梱包。Single はその梱包だけを選ぶ。
    int perInput = first ? (changes && scope != Scope.Single ? 2 : 1) : Expected(scope, false).Count();
    int quantities = changes ? perInput * 2 : perInput;
    var numbers = new List<string>();
    foreach (var (name, run) in operations)
    {
        var seen = new List<Observation>();
        reads.Reset();
        if (run(seen) != total || !seen.SequenceEqual(events))
            throw new InvalidOperationException($"通知不一致 {scope}/{changes}/{first}/{name}");
        if (reads.Quantities != (name == "reuse" ? 0 : quantities))
            throw new InvalidOperationException($"数量の取得回数が異なります。{scope}/{changes}/{first}/{name}");
        if (name == "reuse" && (reads.Keys + reads.Conditions + reads.Packages) != 0)
            throw new InvalidOperationException($"再取得 {scope}/{changes}/{first}");
        numbers.Add($"{name}\t{total.Count}\t{total.Sum}\t{reads.Keys}\t{reads.Conditions}\t{reads.Packages}\t{reads.Quantities}");
    }

    var times = checkOnly ? null : Measure(Cases(Dispatch.Schema(scope, null), changes, first), total);
    for (int i = 0; i < numbers.Count; i++)
        Console.WriteLine($"{scope}\t{(changes ? "changes" : "values")}\t{(first ? "first" : "all")}\t{numbers[i]}\t{times?[i] ?? "-\t-"}");
}

IEnumerable<Observation> Expected(Scope scope, bool changes)
{
    for (int i = 0; i < before.Shipments.Length; i++)
    {
        var shipment = after.Shipments[i];
        if (scope == Scope.Filter && !shipment.Included || scope == Scope.Single && shipment.Id != 7) continue;
        for (int j = 0; j < shipment.Packages.Length; j++)
        {
            if (scope == Scope.Single && j != 1) continue;
            var previous = before.Shipments[i].Packages[j].Quantity;
            var current = shipment.Packages[j].Quantity;
            if (changes && previous == current) continue;
            yield return new(scope == Scope.Position ? i : null, scope == Scope.Position ? null : shipment.Id,
                j, changes ? previous : null, current);
        }
    }
}

(string Name, Func<List<Observation>?, Total> Run)[] Cases(StructureSchema<Dispatch> schema, bool changes, bool first)
{
    Total Visit(List<Observation>? log)
    {
        var sink = new Sink(first, log);
        var complete = changes ? schema.VisitChanges(before, after, ref sink) : schema.VisitValues(after, ref sink);
        if (complete == first) throw new InvalidOperationException("停止状態が一致しません。");
        return sink.Result;
    }

    Total Values(StructureTree result, List<Observation>? log)
    {
        var sink = new Sink(first, log);
        foreach (var value in result.Values)
            if (!sink.Add(null, (Quantity)value.Value!, log is null ? null : value.Path)) break;
        return sink.Result;
    }

    Total Changes(StructureComparison result, List<Observation>? log)
    {
        var sink = new Sink(first, log);
        foreach (var change in result.Changes)
        {
            if (change.Kind != StructureChangeKind.Modified) throw new InvalidOperationException(change.Kind.ToString());
            if (!sink.Add((Quantity)change.Before!.Value!, (Quantity)change.After!.Value!, log is null ? null : change.Path)) break;
        }
        return sink.Result;
    }

    // 一度だけ同じ範囲を列挙してから、二度目以降の取得と時間を測る。
    if (changes)
    {
        var comparison = schema.Compare(before, after);
        Changes(comparison, null);
        return [("visit", Visit), ("new", log => Changes(schema.Compare(before, after), log)),
            ("reuse", log => Changes(comparison, log))];
    }
    var tree = schema.Read(after);
    Values(tree, null);
    return [("visit", Visit), ("new", log => Values(schema.Read(after), log)), ("reuse", log => Values(tree, log))];
}

static string[] Measure((string Name, Func<List<Observation>?, Total> Run)[] cases, Total expected)
{
    const int samples = 7;
    var time = cases.Select(_ => new double[samples]).ToArray();
    var bytes = cases.Select(_ => new long[samples]).ToArray();
    var iterations = new int[cases.Length];
    for (int i = 0; i < cases.Length; i++)
    {
        Batch(i, 3);
        int n = 1;
        while (n < 8192 && Batch(i, n).Time * n < 5_000) n *= 2;
        iterations[i] = n;
    }
    for (int round = 0; round < samples; round++)
    for (int j = 0; j < cases.Length; j++)
    {
        int i = (round + j) % cases.Length;
        (time[i][round], bytes[i][round]) = Batch(i, iterations[i]);
    }
    return cases.Select((_, i) => $"{time[i].Order().ElementAt(samples / 2):F3}\t{bytes[i].Order().ElementAt(samples / 2)}").ToArray();

    (double Time, long Bytes) Batch(int index, int count)
    {
        var run = cases[index].Run;
        long startBytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
            if (run(null) != expected) throw new InvalidOperationException("計時中に結果が異なりました。");
        return (Stopwatch.GetElapsedTime(start).TotalMicroseconds / count,
            (GC.GetAllocatedBytesForCurrentThread() - startBytes) / count);
    }
}

internal readonly record struct Total(int Count, int Sum);
internal readonly record struct Observation(int? Index, int? Key, int Package, Quantity? Before, Quantity After);

internal struct Sink(bool first, List<Observation>? log) : IStructureValueVisitor, IStructureChangeVisitor
{
    internal Total Result;
    public bool Enter(in StructureVisitPath path, StructureGroupKind kind) => true;
    public bool Leave(in StructureVisitPath path, StructureGroupKind kind) => true;
    private static Quantity Read<T>(T value) => typeof(T) == typeof(Quantity)
        ? (Quantity)(object)value! : throw new InvalidOperationException($"宣言型が異なります。{typeof(T)}");

    public bool Value<T>(in StructureVisitPath path, T value)
        => Add(null, Read(value), log is null ? null : path.ToPath());
    public bool Modified<T>(in StructureVisitPath path, T before, T after)
        => Add(Read(before), Read(after), log is null ? null : path.ToPath());
    public bool Structural(StructureChange change) => throw new InvalidOperationException(change.Kind.ToString());

    internal bool Add(Quantity? before, Quantity after, StructurePath? path)
    {
        if (log is not null)
        {
            if (path is not [{ MemberId: "Shipments" }, var shipment, { MemberId: "Packages" },
                { Index: int package }, { MemberId: "Quantity" }])
                throw new InvalidOperationException($"位置が不正です。{path}");
            log.Add(new(shipment.Index, (int?)shipment.Key, package, before, after));
        }
        Result = new(Result.Count + 1, Result.Sum + after.Units - (before?.Units ?? 0));
        return !first;
    }
}
