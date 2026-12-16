using System.Reflection;
using System.Runtime.InteropServices;
using Immutive.StructuralView;

const int Size = 10_000;
const int Samples = 7;
var schema = Order.StructureSchema;
var lines = Order.StructureFields.Lines;
var keyed = schema.WithKey(lines.Source, lines.Id);
#if !BASELINE
CheckBoundaries(keyed);
#endif

Console.WriteLine($"# {RuntimeInformation.FrameworkDescription} {RuntimeInformation.ProcessArchitecture}, {Size} elements, median of {Samples}");
Console.WriteLine("match\tchanges\taction\tcount\tlines\tid\tprice\tquantity\tB/op");
foreach (var (match, definition) in new[] { ("position", schema), ("key", keyed) })
{
    Run(match, definition, 0);
    Run(match, definition, 1_000);
}
Run("key-gap", keyed, 1_000, keyStep: 2);
Run("key-swap", keyed, 1_000, swap: true);

static void Run(string match, StructureSchema<Order> definition, int changes, int keyStep = 1, bool swap = false)
{
    var before = Create(false);
    var after = Create(true);
    var expected = changes + (swap ? 1 : 0);
    var samples = new Dictionary<string, List<long>>();
    var both = new Reads(2, 2 * Size, 2 * Size, 2 * Size);

    Order Create(bool edited)
    {
        var items = new Line[Size];
        for (int i = 0; i < items.Length; i++)
        {
            bool changed = edited && changes > 0 && i % (Size / changes) == 0;
            items[i] = new(i * keyStep, i + 0.5 + (changed ? 1 : 0), i * 2);
        }
        if (edited && swap) (items[0], items[1]) = (items[1], items[0]);
        return new(items);
    }

    for (int round = 0; round <= Samples; ++round)
    {
        // 毎回独立したツリーを用意する。初回だけ予熱として集計から外す。
        var left = definition.Read(before);
        var right = definition.Read(after);
        StructureValue? last = null;
        Measure("read-values", () =>
        {
            int count = 0;
            foreach (var value in left.Values) { last = value; ++count; }
            foreach (var value in right.Values) ++count;
            return count;
        }, 6 * Size, both);

        StructureComparison? fresh = null;
        Measure("compare-inputs-count", () =>
        {
            fresh = definition.Compare(before, after);
            return fresh.Changes.Count();
        }, expected, both);
        Measure("compare-inputs-again", () => fresh!.Changes.Count(), expected);
        if (round == 0) CheckChanges(fresh!, changes, swap);

#if !BASELINE

        StructureComparison? result = null;
        Measure("compare-trees", () =>
        {
            result = definition.CompareTrees(left, right);
            return 1;
        }, 1);
        Measure("count-first", () => result!.Changes.Count(), expected);
        Measure("count-again", () => result!.Changes.Count(), expected);
        Measure("compare-trees-count", () => definition.CompareTrees(left, right).Changes.Count(), expected);
        if (round == 0) CheckChanges(result!, changes, swap);

        // Read しただけで、明細を一つも評価していない側は比較時に読み取る。
        var pending = definition.Read(before);
        Measure("left-unevaluated", () => definition.CompareTrees(pending, right).Changes.Count(), expected, new(1, Size, Size, Size));

        var path = last!.Path;
        int Find() => left.TryGetNode(path, out var node) && Equals(node.Value, last.Value) ? 1 : 0;
        Measure("find-first", Find, 1);
        Measure("find-again", Find, 1);

        // 原因調査専用。同じ差分を内部で先に列挙し、公開用の変更への変換だけを分けて測る。
        var diagnostic = definition.CompareTrees(left, right);
        var internalChanges = GetInternalChanges(diagnostic);
        Measure("internal-count", () => internalChanges().Count(), expected);
        Measure("public-after-internal", () => diagnostic.Changes.Count(), expected);
#endif

        void Measure(string action, Func<int> operation, int expectedCount, Reads expectedReads = default)
        {
            Reads.Current = default;
            long start = GC.GetAllocatedBytesForCurrentThread();
            var count = operation();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            var reads = Reads.Current;
            if (count != expectedCount || reads != expectedReads)
                throw new InvalidOperationException($"{match} {action} expected {expectedCount}/{expectedReads}, observed {count}/{reads}");
            if (round == 0) { samples.Add(action, []); return; }
            var bytes = samples[action];
            bytes.Add(allocated);
            if (round != Samples) return;
            bytes.Sort();
            Console.WriteLine($"{match}\t{expected}\t{action}\t{count}\t{reads.Lines}\t{reads.Id}\t{reads.Price}\t{reads.Quantity}\t{bytes[Samples / 2]}");
        }
    }
}

static void CheckChanges(StructureComparison result, int changes, bool swap)
{
    // 件数だけを測る箇所とは分け、変更の種類と内容も確認する。
    int modified = 0, reordered = 0;
    foreach (var change in result.Changes)
    {
        if (change.Kind == StructureChangeKind.Modified && change.Path[^1].MemberId == "Price" &&
            change.Before?.Value is double left && change.After?.Value is double right && right - left == 1)
            ++modified;
        else if (change.Kind == StructureChangeKind.Reordered &&
                 change.BeforeOrder is [0, 1, ..] && change.AfterOrder is [1, 0, ..] &&
                 change.BeforeOrder.Count == Size && change.AfterOrder.Count == Size)
            ++reordered;
        else throw new InvalidOperationException($"想定外の変更 {change.Kind} {change.Path}");
    }
    if (modified != changes || reordered != (swap ? 1 : 0))
        throw new InvalidOperationException("単価の変更と並べ替えの内訳が異なります。");
}

#if !BASELINE
static Func<IEnumerable<object>> GetInternalChanges(StructureComparison comparison)
{
    // d792d8d の内部実装の調査だけに使用する。Reflection は測定区間の外で完結させる。
    var field = typeof(StructureComparison).GetField("inner", BindingFlags.NonPublic | BindingFlags.Instance);
    var inner = field?.GetValue(comparison) ?? throw new MissingFieldException("inner");
    var getter = inner.GetType().GetProperty("Changes")?.GetMethod ?? throw new MissingMemberException("Changes");
    return getter.CreateDelegate<Func<IEnumerable<object>>>(inner);
}

static void CheckBoundaries(StructureSchema<Order> schema)
{
    var before = new Order([new(7, 100, 1)]);
    var after = new Order([new(7, 50, 1)]);
    var missing = schema.Read(new Order([]));
    var present = schema.Read(after);
    var pricePath = present.Values.Single(v => v.Path[^1].MemberId == "Price").Path;
    if (missing.TryGetNode(pricePath, out _) ||
        schema.CompareTrees(missing, present).Changes.Single().Kind != StructureChangeKind.Added)
        throw new InvalidOperationException("新しい明細を識別できません。");

    var lines = Order.StructureFields.Lines;
    var selected = schema.Select(schema.GetRepeat(lines.Source).Where(lines.Price, p => p >= 100).Get(lines.Price));
    Reads.Current = default;
    var left = selected.Read(before);
    var right = selected.Read(after);
    if (left.Values.Single().Value is not 100d || right.Values.Any() || right.TryGetNode(pricePath, out _))
        throw new InvalidOperationException("単独取得した対象が異なります。");
    var reads = Reads.Current;
    var comparison = selected.CompareTrees(left, right);
    if (comparison.Changes.Single() is not { Kind: StructureChangeKind.Modified, Before.Value: 100d, After.Value: 50d } ||
        !comparison.After.TryGetNode(pricePath, out var node) || node.Value is not 50d ||
        right.TryGetNode(pricePath, out _) || reads.Price != 2 || Reads.Current != reads)
        throw new InvalidOperationException("片側だけが条件を満たした明細を再利用できません。");
}

#endif

internal record struct Reads(int Lines, int Id, int Price, int Quantity)
{
    internal static Reads Current;
}

[GenerateStructureSchema("orders")]
internal sealed class Order(Line[] lines)
{
    public Line[] Lines { get { Reads.Current.Lines++; return lines; } }
}

internal sealed class Line(int id, double price, double quantity)
{
    public int Id { get { Reads.Current.Id++; return id; } }
    public double Price { get { Reads.Current.Price++; return price; } }
    public double Quantity { get { Reads.Current.Quantity++; return quantity; } }
}
