using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Immutive.StructuralView;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is not ([] or ["--check"])) throw new ArgumentException("引数は --check のみ指定できます。");
bool checkOnly = args.Length != 0;
const int size = 512;
CheckMixedChanges();
var view = Order.Define();
var before = new Order(Enumerable.Range(0, size).Select(i => new Line(i + 7, 1200m + i, i % 4 + 1)).ToArray());
Console.WriteLine($"# .NET {Environment.Version}, {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, N={size}");
if (!checkOnly) Console.WriteLine("changes\tread\tmethod\titerations\tmedian_us\tB/op");
foreach (int count in new[] { 0, 8, size })
{
    var after = new Order(before.Lines.Select((line, index) =>
        line with { UnitPrice = line.UnitPrice + (count == size || count == 8 && index % 64 == 31 ? 0.5m : 0m) }).ToArray());
    var cached = view.Compare(before, after).Changes;
    var full = Visitor.Read(cached, false);
    if (full.Count != count) throw new InvalidOperationException();
    foreach (bool first in new[] { false, true })
    {
        var expected = new Result();
        for (int i = 0; i < size; i++)
            if (before.Lines[i].UnitPrice != after.Lines[i].UnitPrice)
            {
                expected.Price(before.Lines[i].UnitPrice, after.Lines[i].UnitPrice);
                if (first) break;
            }
        Measure(count, first, expected,
            ("visit", () => Visitor.Visit(view, before, after, first)),
            ("compare", () => Visitor.Read(view.Compare(before, after).Changes, first)),
            ("adapt", () => Visitor.Read(LineChange.Adapt(view.Compare(before, after).Changes), first)),
            ("adapt-class", () => Visitor.Read(ChangeCase.Adapt(view.Compare(before, after).Changes), first)),
            ("cached", () => Visitor.Read(cached, first)),
            ("cached-adapt", () => Visitor.Read(LineChange.Adapt(cached), first)),
            ("cached-adapt-class", () => Visitor.Read(ChangeCase.Adapt(cached), first)),
            ("direct-push", () => before.Push(after, first, false)),
            ("direct-push-union", () => before.Push(after, first, true)),
            ("direct-yield-union", () => Visitor.Read(before.Pull(after), first)),
            ("direct-yield-class", () => Visitor.Read(before.PullCases(after), first)));
    }
}
if (checkOnly) Console.WriteLine("全方式の値と順序を確認しました。");

static void CheckMixedChanges()
{
    var view = Order.Define(includeDiscount: true);
    var before = new Order([new(1, 12, 1), new(2, 7, 2, 5), new(3, 20, 3)]);
    var after = new Order([new(2, 8, 2), new(4, 10, 1), new(1, 12, 4, 6)]);
    var changes = view.Compare(before, after).Changes;
    var union = LineChange.Adapt(changes).ToArray();
    if (union.Length != 7 || union.Single(c => c.Tag == Kind.Price).Price != new Modified<decimal>(7, 8) ||
        union.Single(c => c.Tag == Kind.Quantity).Quantity != new Modified<int>(1, 4) ||
        !union.Any(c => c.Tag == Kind.Discount && c.Discount == new Modified<int?>(null, 6)) ||
        !union.Any(c => c.Tag == Kind.Discount && c.Discount == new Modified<int?>(5, null)) ||
        union.Single(c => c.Tag == Kind.Added).AddedId != 4 || union.Single(c => c.Tag == Kind.Removed).RemovedId != 3 ||
        union.Single(c => c.Tag == Kind.Reordered).Order is not { Before: [1, 2], After: [2, 1] })
        throw new InvalidOperationException("複数種類の変更を正しく変換できません。");
    var aligned = new Order([new(1, 13, 4), before.Lines[1], before.Lines[2]]);
    foreach (bool first in new[] { false, true })
    {
        var result = Visitor.Read(union, first);
        if (result != Visitor.Visit(view, before, after, first) || result != Visitor.Read(changes, first) ||
            result != Visitor.Read(ChangeCase.Adapt(changes), first))
            throw new InvalidOperationException("変更の値または順序が異なります。");

        var expected = Visitor.Visit(view, before, aligned, first);
        if (expected.Count != (first ? 1 : 2) || expected != before.Push(aligned, first, false) ||
            expected != before.Push(aligned, first, true) || expected != Visitor.Read(before.Pull(aligned), first) ||
            expected != Visitor.Read(before.PullCases(aligned), first))
            throw new InvalidOperationException("単価と数量の直接比較が一致しません。");
    }
}

void Measure(int count, bool first, Result expected, params (string Name, Func<Result> Run)[] methods)
{
    foreach (var method in methods)
        if (method.Run() != expected) throw new InvalidOperationException(method.Name);
    if (checkOnly) return;
    const int rounds = 9;
    var iterations = new int[methods.Length];
    var samples = new (double Us, long Bytes)[methods.Length, rounds];
    for (int i = 0; i < methods.Length; i++)
    {
        int n = 8;
        while (n < 262144)
        {
            double a = Sample(methods[i].Run, n).Us;
            double b = Sample(methods[i].Run, n).Us;
            if (Math.Min(a, b) * n >= 5000) break;
            n *= 2;
        }
        iterations[i] = n;
    }
    // 標本ごとに測る順番を変える。計時中の処理は同じ入力と同じ受け取り方で繰り返す。
    for (int r = 0; r < rounds; r++)
        for (int j = 0; j < methods.Length; j++)
        {
            int i = (r + j) % methods.Length;
            samples[i, r] = Sample(methods[i].Run, iterations[i]);
        }
    for (int i = 0; i < methods.Length; i++)
    {
        var range = Enumerable.Range(0, rounds);
        double median = range.Select(r => samples[i, r].Us).Order().ElementAt(rounds / 2);
        long bytes = range.Select(r => samples[i, r].Bytes).Order().ElementAt(rounds / 2);
        Console.WriteLine($"{count}\t{(first ? "first" : "all")}\t{methods[i].Name}\t{iterations[i]}\t{median:F3}\t{bytes}");
    }
}

static (double Us, long Bytes) Sample(Func<Result> run, int n)
{
    long sum = 0;
    long allocated = GC.GetAllocatedBytesForCurrentThread();
    long start = Stopwatch.GetTimestamp();
    for (int i = 0; i < n; i++)
    {
        var result = run();
        sum = unchecked(sum + result.Checksum + result.Count);
    }
    long elapsed = Stopwatch.GetTimestamp() - start;
    long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
    GC.KeepAlive(sum);
    return (elapsed * 1_000_000d / Stopwatch.Frequency / n, bytes / n);
}
