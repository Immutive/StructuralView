using System.Runtime.CompilerServices;
using Immutive.StructuralView;

CheckPartialEnumeration();
CheckFailure();
CheckPaths();
CheckLifetime();
CheckNestedKeys();
TreeReuse.Check();
Console.WriteLine("差分の遅延評価、再列挙、実際のキーと位置を確認しました。");

static StructureSchema<Order> Orders(Func<Line, decimal> read, bool keyed = true)
{
    var lines = StructureSchema.Define<Line>("line", b => b.Scalar("UnitPrice", read));
    return StructureSchema.Define<Order>("order", b =>
    {
        if (keyed) b.Repeat("Lines", x => x.Lines, x => x.Id, lines, StringComparer.OrdinalIgnoreCase);
        else b.Repeat("Lines", x => x.Lines, lines);
    });
}

static void CheckPartialEnumeration()
{
    int reads = 0;
    var schema = Orders(x => { Interlocked.Increment(ref reads); return x.UnitPrice; });
    var before = new Order("order", Enumerable.Range(0, 64).Select(i => new Line($"row{i}", i)).ToArray());
    var after = new Order("order", before.Lines.Select(x => new Line(x.Id.ToUpperInvariant(), x.UnitPrice + 1)).ToArray());
    var comparison = schema.Compare(before, after);
    var changes = comparison.Changes;
    using var cursor = changes.GetEnumerator();
    Check(reads == 0);
    Check(cursor.MoveNext() && reads == 2);
    Check(comparison.HasChanges && ReferenceEquals(cursor.Current, changes.First()) && reads == 2);

    // 最初の列挙を途中で止めたまま、他の読み手が最後まで進む。
    var snapshots = new StructureChange[8][];
    Parallel.For(0, snapshots.Length, i =>
    {
        snapshots[i] = (i % 2 == 0 ? changes : comparison.Changes).ToArray();
        Check(snapshots[i][0].Before!.Path[1].Key is "row0");
        Check(snapshots[i][0].After!.Path[1].Key is "ROW0");
    });
    var all = changes.ToArray();
    Check(all.Length == before.Lines.Count && snapshots.All(x => x.SequenceEqual(all)));
    int index = 0;
    do Check(ReferenceEquals(cursor.Current, all[index++])); while (cursor.MoveNext());
    Check(index == all.Length && reads == 2 * index);
}

static void CheckFailure()
{
    int attempts = 0;
    var failure = new InvalidOperationException("unavailable");
    var schema = Orders(x =>
    {
        if (x.UnitPrice >= 0) return x.UnitPrice;
        Interlocked.Increment(ref attempts);
        throw failure;
    });
    var comparison = schema.Compare(new("order", [new("a", 1), new("b", -1)]),
        new("order", [new("a", 2), new("b", 3)]));
    var first = comparison.Changes.First();
    Check(attempts == 0);
    Parallel.For(0, 8, _ =>
    {
        using var cursor = comparison.Changes.GetEnumerator();
        Check(cursor.MoveNext() && ReferenceEquals(first, cursor.Current));
        try { cursor.MoveNext(); }
        catch (InvalidOperationException error) when (ReferenceEquals(failure, error)) { return; }
        throw new InvalidOperationException("未評価の変更に到達した時点で同じ例外を返してください。");
    });
    Check(attempts == 1 && ReferenceEquals(first, comparison.Changes.First()));
}

static void CheckPaths()
{
    var orders = Orders(x => x.UnitPrice);
    var batch = StructureSchema.Define<Batch>("batch", b =>
        b.Repeat("Orders", x => x.Orders, x => x.Id, orders, StringComparer.OrdinalIgnoreCase));
    var before = new Order("order", [new("old", 1), new("b", 2), new("c", 3)]);
    var after = new Order("ORDER", [new("B", 2), new("new", 1), new("C", 4)]);
    var changes = batch.Compare(new([before]), new([after])).Changes.ToArray();
    Check(changes.Length == 3);
    var removed = changes.Single(x => x.Kind == StructureChangeKind.Removed);
    var added = changes.Single(x => x.Kind == StructureChangeKind.Added);
    var edited = changes.Single(x => x.Kind == StructureChangeKind.Modified);
    Check(removed.After is null && removed.Before!.Path is [_, { Key: "order" }, _, { Key: "old" }]);
    Check(added.Before is null && added.After!.Path is [_, { Key: "ORDER" }, _, { Key: "new" }]);
    Check(edited.Before!.Path is [_, { Key: "order" }, _, { Key: "c" }, _]);
    Check(edited.After!.Path is [_, { Key: "ORDER" }, _, { Key: "C" }, _]);

    var positions = Orders(x => x.UnitPrice, keyed: false);
    var lines = positions.GetRepeat<Line>("Lines");
    var last = positions.Select(lines.ByIndex(2).Get(lines.Element.GetField<decimal>("UnitPrice")));
    var change = last.Compare(before, after).Changes.Single();
    Check(change.Before!.Path[1].Index == 2 && change.After!.Path[1].Index == 2);
    var selected = last.Read(before);
    Check(selected.TryGetNode(change.After!.Path, out var value) && value.Value is 3m);
    Check(!selected.TryGetNode(positions.Read(before).Values.First().Path, out _));

    var labels = StructureSchema.Define<Order>("labels", b => b.Scalar<string?>("Label", _ => null));
    var noLabel = labels.Read(before);
    Check(noLabel.TryGetNode(noLabel.Values.Single().Path, out var label) && label.Value is null);
    Check(!noLabel.TryGetNode(change.Before!.Path, out _));

    var storedBefore = batch.Read(new([before]));
    var storedAfter = batch.Read(new([after]));
    Check(storedBefore.TryGetNode(edited.After!.Path, out var actual) &&
        actual.Path is [_, { Key: "order" }, _, { Key: "c" }, _] && actual.Value is 3m);
    Check(storedBefore.TryGetNode(removed.Before!.Path, out _) && !storedAfter.TryGetNode(removed.Before.Path, out _));
    Check(storedAfter.TryGetNode(added.After!.Path, out _) && !storedBefore.TryGetNode(added.After.Path, out _));
}

static void CheckLifetime()
{
    var (changes, before, after) = Detached();
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    Check(!before.IsAlive && !after.IsAlive);
    Check(changes.Single().After!.Value is 2m);
}

static void CheckNestedKeys()
{
    Func<KeyedLine, int> key = x => x.Id;
    var detail = StructureSchema.Define<Detail>("detail", b => b.Scalar("Amount", x => x.Amount));
    StructureSchema<KeyedOrder> Define(Func<KeyedLine, int> field)
    {
        var lines = StructureSchema.Define<KeyedLine>("line", b =>
        {
            b.Scalar("Code", field);
            b.Group("Detail", x => x.Detail, detail);
        });
        return StructureSchema.Define<KeyedOrder>("order", b => b.Repeat("Lines", x => x.Lines, key, lines));
    }

    foreach (var schema in new[] { Define(key), StructureSchema.From<KeyedOrder>("order"), KeyedOrder.StructureSchema })
    {
        var lines = schema.GetRepeat<KeyedLine>("Lines");
        var code = lines.Element.GetField<int>("Code");
        var amount = lines.Element.GetField<int>("Detail", "Amount");
        var filtered = schema.Select(lines.Where(code, value => value == 7).Get(amount));

        var line = new KeyedLine(7, new(100));
        var read = schema.Read(new([line]));
        Check(read.Values.Select(x => x.Value).SequenceEqual([7, 100]));
        Check(read.Values.Count() == 2 && line.KeyReads == 1);

        var included = new KeyedLine(7, new(100));
        var excluded = new KeyedLine(8, new(200));
        Check(filtered.Read(new([included, excluded])).Values.Single().Value is 100);
        Check(included.KeyReads == 1 && excluded.KeyReads == 1);

        foreach (var comparisonSchema in new[] { schema, filtered })
        {
            var before = new KeyedLine(7, new(100));
            var after = new KeyedLine(7, new(120));
            var comparison = comparisonSchema.Compare(new([before]), new([after]));
            Check(comparison.HasChanges);
            Check(comparison.Changes.Single() is { Before.Value: 100, After.Value: 120 });
            Check(comparison.Before.Values.Last().Value is 100 && comparison.After.Values.Last().Value is 120);
            Check(before.KeyReads == 1 && after.KeyReads == 1);
        }
    }

    // 項目名と型が同じでも、別の取得関数の結果を行キーで置き換えない。
    var distinct = Define(x => x.Detail.Amount);
    var scalar = distinct.Read(new([new(7, new(100))])).Values.First();
    Check(scalar.Value is 100 && scalar.Path[1].Key is 7);
}

// 比較結果を手放し、差分の列挙だけを保持する。キーの復元後に元の明細一覧は不要。
[MethodImpl(MethodImplOptions.NoInlining)]
static (IEnumerable<StructureChange>, WeakReference, WeakReference) Detached()
{
    var before = new Order("order", [new("a", 1)]);
    var after = new Order("order", [new("A", 2)]);
    var changes = Orders(x => x.UnitPrice).Compare(before, after).Changes;
    Check(changes.Single().Before!.Path[1].Key is "a");
    return (changes, new(before.Lines), new(after.Lines));
}

static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string? expression = null)
{
    if (!condition) throw new InvalidOperationException(expression);
}

internal sealed record Batch(IReadOnlyList<Order> Orders);
internal sealed record Order(string Id, IReadOnlyList<Line> Lines);
internal sealed record Line(string Id, decimal UnitPrice);

[GenerateStructureSchema("order")]
internal sealed record KeyedOrder(IReadOnlyList<KeyedLine> Lines);
internal sealed record Detail(int Amount);
internal sealed class KeyedLine(int id, Detail detail)
{
    internal int KeyReads;
    [StructureSchemaKey, StructureSchemaMemberId("Code")]
    public int Id { get { Interlocked.Increment(ref KeyReads); return id; } }
    public Detail Detail => detail;
}
