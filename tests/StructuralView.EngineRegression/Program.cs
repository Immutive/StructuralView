using Result = Immutive.StructuralView.StructureComparison;
using System.Globalization;
using System.Runtime.CompilerServices;
using Immutive.StructuralView.Engine;

var cases = new (string Name, Action Run)[]
{
    ("動的定義: 最初の差分で停止し、評価済みの例外を共有", () => LazyFailure(false)),
    ("Reflection: 最初の差分で停止し、評価済みの例外を共有", () => LazyFailure(true)),
    ("動的定義: 並行列挙と描画で値と変更イベントを共有", () => ConcurrentReuse(false)),
    ("Reflection: 並行列挙と描画で値と変更イベントを共有", () => ConcurrentReuse(true)),
    ("型付きメンバーの並行取得と比較で値・比較結果・差分を共有", TypedConcurrentReuse),
    ("型付きメンバーの並行取得と比較でGetter例外を共有", TypedConcurrentFailure),
    ("メンバーの並行比較でComparer例外を一度だけ評価し成功Getterを共有", TypedConcurrentComparerFailure),
    ("動的定義で繰り返し要素の独自比較器と遅延評価を維持", () => TypedComparer(false)),
    ("Reflectionで繰り返し要素の独自比較器と遅延評価を維持", () => TypedComparer(true)),
    ("動的定義: キー照合と値取得でキーGetterを共有", () => KeyGetterReuse(false)),
    ("Reflection: キー照合と値取得でキーGetterを共有", () => KeyGetterReuse(true)),
    ("単一値の繰り返しでNaNと符号付きゼロの値等価性を維持", ScalarEquality),
    ("繰り返しが入れ子でも単一値とメンバーが一つのグループを区別", ElementShapes),
    ("Visitで型付きメンバーを集計し、停止時に構造体を返す", TypedValueVisit),
    ("Visitでメンバーの取得中に例外が発生しても構造体を返す", TypedChangeFailure),
    ("Visitで型付きメンバーにも独自比較器を使う", TypedCustomPolicy),
};

int failures = 0;
foreach (var (name, run) in cases)
{
    try { run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception error)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {name}\n{error}");
    }
}
Console.WriteLine($"Engine regression: {cases.Length - failures}/{cases.Length} passed.");
return failures == 0 ? 0 : 1;

static FieldSchema<Probe> ProbeSchema() => FieldSchema<Probe>.Define(fields =>
{
    fields.Scalar(new("A"), input => input.A);
    fields.Scalar(new("Z"), input => input.Z);
});

static Comparison CompareProbe(Probe before, Probe after, bool reflection)
    => reflection ? ReflectionSchema.CompareStructure(before, after) : ProbeSchema().CompareStructure(before, after);

static void LazyFailure(bool reflection)
{
    var before = new Probe(1, 3);
    var after = new Probe(2, 4, failLast: true);
    var comparison = CompareProbe(before, after, reflection);
    Check.Equal(0, before.ReadCount() + after.ReadCount(), "比較結果を作った時点ではGetterを読まない");
    Check.True(comparison.HasChanges, "最初の値が異なる");
    Check.Equal(1, before.FirstReads());
    Check.Equal(1, after.FirstReads());
    Check.Equal(0, before.LastReads() + after.LastReads(), "HasChangesは残りのGetterを読まない");
    var first = Check.Is<Change.Modified>(comparison.Changes.First());
    Check.True(comparison.Before.TryGetNode(first.Path, out var left));
    Check.True(comparison.After.TryGetNode(first.Path, out var right));
    Check.Same(first.Before, left);
    Check.Same(first.After, right);
    var failure = Check.Throws<InvalidOperationException>(() => comparison.Changes.ToArray());
    Check.Equal("late getter failure", failure.Message);
    Check.Same(failure, Check.Throws<InvalidOperationException>(() => comparison.Changes.ToArray()));
    Check.Same(failure, Check.Throws<InvalidOperationException>(() => new Result(comparison).RenderMarkdown()));
    Check.Same(first, comparison.Changes.First());
    Check.True(comparison.HasChanges);
    Check.Equal(2, before.ReadCount());
    Check.Equal(2, after.ReadCount(), "失敗したGetterも再実行しない");
}

static void ConcurrentReuse(bool reflection)
{
    var before = new Probe(1, 3);
    var after = new Probe(2, 4);
    var comparison = CompareProbe(before, after, reflection);
    var observed = new Change[24][];
    Parallel.For(0, observed.Length, index =>
    {
        Check.True(comparison.HasChanges);
        observed[index] = comparison.Changes.ToArray();
        Check.True(new Result(comparison).RenderMarkdown(new() { Culture = CultureInfo.InvariantCulture, UICulture = CultureInfo.InvariantCulture }).Length > 0);
    });
    var completed = comparison.Changes.ToArray();
    Check.Equal(2, completed.Length);
    foreach (var changes in observed)
        for (int i = 0; i < completed.Length; i++) Check.Same(completed[i], changes[i]);
    var projection = comparison.Project(changesOnly: false);
    foreach (var change in completed)
        Check.True(projection.Changes.Any(item => ReferenceEquals(item.Change, change)));
    Check.Equal(2, before.ReadCount());
    Check.Equal(2, after.ReadCount());
}

static FieldSchema<RowBatch> RowSchema()
{
    var row = FieldSchema<Row>.Define(fields =>
    {
        fields.Scalar(new("A"), input => input.A);
        fields.Scalar(new("B"), input => input.B);
    });
    return FieldSchema<RowBatch>.Define(fields => fields.Repeat(new("Rows"), input => input.Rows, row));
}

static void TypedComparer(bool reflection)
{
    Row[] left = [new(1, 1), new(2, 2), new(3, 3)];
    Row[] right = [new(11, 1), new(4, 2), new(13, 9)];
    var counter = new ModuloComparer();
    var builder = StructureConfiguration.CreateBuilder();
    builder.For<int>().Equality(counter);
    var options = builder.Build();
    var comparison = reflection
        ? ReflectionSchema.CompareStructure(new RowBatch(left), new RowBatch(right), options)
        : RowSchema().CompareStructure(new(left), new(right), options);
    Check.True(comparison.HasChanges);
    Check.Equal(2, counter.Calls, "要素0は独自比較で等価、要素1のAで停止");
    Check.Equal(0, left[1].BReads() + left[2].AReads() + left[2].BReads());
    var rows = Check.Is<StructureNode.Group>(comparison.Before.GetChildren().Single());
    Check.True(rows.TypedElements is not null, "型付きの値保持経路を維持");
    var first = comparison.Changes.First();
    var changes = comparison.Changes.ToArray();
    Check.Equal(2, changes.Length);
    Check.Equal(3, counter.Calls);
    Check.Same(first, changes[0]);
    _ = new Result(comparison).RenderMarkdown(new() { DifferencesOnly = false });
    _ = comparison.Before.EnumerateNodes().ToArray();
    _ = comparison.After.EnumerateScalars().ToArray();
    Check.Equal(3, counter.Calls, "表示や再列挙でComparerを再実行しない");
    foreach (var input in left.Concat(right))
    {
        Check.Equal(1, input.AReads());
        Check.Equal(1, input.BReads());
    }
}

static void TypedConcurrentReuse()
{
    // Cross a deferred page boundary while several consumers first touch the
    // same retained values, nodes and change events through different APIs.
    var left = Enumerable.Range(0, 65).Select(i => new Row(i, i + .5)).ToArray();
    var right = Enumerable.Range(0, 65).Select(i => new Row(i + 1, i + .5)).ToArray();
    var comparer = new ConcurrentIntComparer();
    var options = StructureConfiguration.CreateBuilder();
    options.For<int>().Equality(comparer);
    var comparison = RowSchema().CompareStructure(new(left), new(right), options.Build());
    Check.True(Check.Is<StructureNode.Group>(comparison.Before.GetChildren().Single()).TypedElements is not null);
    var observed = new Change[16][];
    Parallel.For(0, observed.Length, index =>
    {
        if ((index & 1) == 0)
        {
            Check.Equal(4192.5, Sum(comparison.Before));
            Check.Equal(4257.5, Sum(comparison.After));
        }
        else Check.True(comparison.HasChanges);
        observed[index] = comparison.Changes.ToArray();
        Check.Equal(4192.5, Sum(comparison.Before));
        Check.Equal(4257.5, Sum(comparison.After));
    });
    var completed = comparison.Changes.ToArray();
    Check.Equal(65, completed.Length);
    foreach (var changes in observed)
    {
        Check.Equal(completed.Length, changes.Length);
        for (int index = 0; index < completed.Length; index++) Check.Same(completed[index], changes[index]);
    }
    Check.Equal(65, comparer.Calls, "比較結果の再利用でComparerを重複実行しない");
    foreach (var row in left.Concat(right))
    {
        Check.Equal(1, row.AReads());
        Check.Equal(1, row.BReads());
    }

    static double Sum(StructureNode root)
    {
        double result = 0;
        foreach (var entry in root.EnumerateScalars())
            result += entry.Scalar.Value switch
            {
                int value => value,
                double value => value,
                _ => throw new InvalidOperationException("Expected an int or double member.")
            };
        return result;
    }
}

static void TypedConcurrentFailure()
{
    var schema = FieldSchema<ProbeBatch>.Define(fields =>
        fields.Repeat(new("Rows"), input => input.Rows, ProbeSchema()));
    Probe[] left = [new(1, 3), new(2, 4)];
    Probe[] right = [new(2, 5), new(3, 6, failLast: true)];
    var comparison = schema.CompareStructure(new(left), new(right));
    Check.True(comparison.HasChanges);
    var first = comparison.Changes.First();
    var failures = new InvalidOperationException[16];
    Parallel.For(0, failures.Length, index =>
        failures[index] = Check.Throws<InvalidOperationException>(() =>
        {
            if ((index & 1) == 0) _ = comparison.Changes.ToArray();
            else _ = comparison.After.EnumerateScalars().ToArray();
        }));
    Check.Equal("late getter failure", failures[0].Message);
    foreach (var failure in failures) Check.Same(failures[0], failure);
    Check.Same(first, comparison.Changes.First());
    Check.True(comparison.HasChanges);
    Check.Equal(4, comparison.Before.EnumerateScalars().Count());
    foreach (var row in left.Concat(right))
    {
        Check.Equal(1, row.FirstReads());
        Check.Equal(1, row.LastReads(), "失敗したGetterも同じ評価結果では一回だけ実行する");
    }
}

static void TypedConcurrentComparerFailure()
{
    // The comparer fails at the first pair. Independent value traversal still
    // crosses the 64-slot page boundary and must reuse successful getter slots.
    var left = Enumerable.Range(0, 65).Select(i => new Row(i, i + .5)).ToArray();
    var right = Enumerable.Range(0, 65).Select(i => new Row(i + 1, i + .5)).ToArray();
    var failure = new InvalidOperationException("shared comparer failure");
    var comparer = new ThrowingIntComparer(failure);
    var options = StructureConfiguration.CreateBuilder();
    options.For<int>().Equality(comparer);
    var comparison = RowSchema().CompareStructure(new(left), new(right), options.Build());
    Check.True(Check.Is<StructureNode.Group>(comparison.Before.GetChildren().Single()).TypedElements is not null);
    Check.Equal(0, comparer.Calls);

    var failures = new InvalidOperationException[16];
    Parallel.For(0, failures.Length, index =>
    {
        if ((index & 1) == 0)
        {
            Check.Equal(130, comparison.Before.EnumerateScalars().Count());
            Check.Equal(130, comparison.After.EnumerateScalars().Count());
        }
        failures[index] = Check.Throws<InvalidOperationException>(() =>
        {
            switch (index % 3)
            {
                case 0: _ = comparison.HasChanges; break;
                case 1: _ = comparison.Changes.ToArray(); break;
                default: _ = new Result(comparison).RenderMarkdown(); break;
            }
        });
        Check.Equal(130, comparison.Before.EnumerateScalars().Count());
        Check.Equal(130, comparison.After.EnumerateScalars().Count());
    });

    foreach (var actual in failures) Check.Same(failure, actual);
    Check.Same(failure, Check.Throws<InvalidOperationException>(() => _ = comparison.HasChanges));
    Check.Same(failure, Check.Throws<InvalidOperationException>(() => comparison.Changes.ToArray()));
    Check.Same(failure, Check.Throws<InvalidOperationException>(() => new Result(comparison).RenderMarkdown()));
    Check.Equal(1, comparer.Calls, "失敗したComparerも同じ比較結果では一回だけ実行する");
    foreach (var row in left.Concat(right))
    {
        Check.Equal(1, row.AReads(), "Comparerの失敗後も成功したGetterを共有する");
        Check.Equal(1, row.BReads(), "Comparerが未評価の項目も値の取得は一回だけ行う");
    }
}

static void KeyGetterReuse(bool reflection)
{
    KeyRow[] before = [new("a", 1), new("b", 2), new("c", 3)];
    KeyRow[] after = [new("B", 20), new("a", 1), new("d", 4)];
    Comparison comparison;
    if (reflection)
    {
        var builder = StructureConfiguration.CreateBuilder();
        builder.For<KeyRow>().KeyMember(row => row.Id, StringComparer.OrdinalIgnoreCase);
        comparison = ReflectionSchema.CompareStructure(new KeyBatch(before), new KeyBatch(after), builder.Build());
    }
    else
    {
        Func<KeyRow, string> key = row => row.Id;
        var row = FieldSchema<KeyRow>.Define(fields =>
        {
            fields.Scalar(new("Id"), key);
            fields.Scalar(new("Price"), input => input.Price);
        });
        var schema = FieldSchema<KeyBatch>.Define(fields =>
            fields.Repeat(new("Rows"), input => input.Rows, key, row, StringComparer.OrdinalIgnoreCase));
        comparison = schema.CompareStructure(new(before), new(after));
    }
    var changes = comparison.Changes.ToArray();
    Check.Equal(1, changes.OfType<Change.Added>().Count());
    Check.Equal(1, changes.OfType<Change.Removed>().Count());
    var reorder = changes.OfType<Change.Reordered>().Single();
    Check.Sequence(["a", "b"], reorder.BeforeOrder.Select(key => (string)key.Value!));
    Check.Sequence(["B", "a"], reorder.AfterOrder.Select(key => (string)key.Value!));
    var identityChange = changes.OfType<Change.Modified>().Single(change => change.Path.LastSegment is PathSegment.Member { Id: "Id" });
    Check.Equal("b", Check.Is<StructureNode.Scalar>(identityChange.Before).Value);
    Check.Equal("B", Check.Is<StructureNode.Scalar>(identityChange.After).Value);
    var rows = Check.Is<StructureNode.Group>(comparison.Before.GetChildren().Single());
    Check.True(rows.TypedElements is not null);
    _ = comparison.Before.EnumerateNodes().ToArray();
    _ = comparison.After.EnumerateNodes().ToArray();
    _ = new Result(comparison).RenderMarkdown();
    foreach (var row in before.Concat(after))
    {
        Check.Equal(1, row.KeyReads(), "キー照合と項目表示で同じGetter値を共有");
        Check.Equal(1, row.PriceReads());
    }
}

static void ScalarEquality()
{
    var left = new double[600];
    var right = new double[600];
    left[0] = -0d;
    left[300] = double.NaN;
    right[300] = BitConverter.Int64BitsToDouble(unchecked((long)0x7ff8000000000001UL));
    right[599] = double.PositiveInfinity;
    var comparison = ReflectionSchema.CompareStructure(new Amount(left), new Amount(right));
    var change = Check.Is<Change.Modified>(comparison.Changes.Single());
    Check.Equal(599, Check.Is<PathSegment.Index>(change.Path.LastSegment).Position);
    Check.Equal(double.PositiveInfinity, Check.Is<StructureNode.Scalar>(change.After).Value);
    Check.True(comparison.Before.TryGetNode(change.Path, out var original));
    Check.Same(change.Before, original);
}

static void ElementShapes()
{
    var comparison = ReflectionSchema.CompareStructure(
        new Invoice([new([10, 20], [new(10), new(20), new(30)])]),
        new Invoice([new([10, 21, 30], [new(10), new(21)])]));
    var order = comparison.Root.Children.Single().Children.Single();
    var amounts = order.Children[0];
    var charges = order.Children[1];
    foreach (var sequence in order.Children)
    {
        Check.True(Check.Is<StructureNode.Group>(sequence.Before).TypedElements is not null);
        Check.False(sequence.ChildHasChanges(0));
        Check.True(sequence.ChildHasChanges(1));
        Check.True(sequence.ChildHasChanges(2));
    }

    var changes = comparison.Changes.ToArray();
    Check.Equal(4, changes.Length);
    var leaf = amounts.Children[1];
    Check.Equal(0, leaf.Children.Count);
    Check.Same(changes[0], leaf.DirectChange);
    Check.Equal(1, Check.Is<PathSegment.Index>(changes[0].Path.LastSegment).Position);
    Check.Same(Check.Is<Change.Added>(changes[1]), amounts.Children[2].DirectChange);

    var group = charges.Children[1];
    Check.True(group.DirectChange is null);
    Check.True(group.ChildHasChanges(0));
    Check.Same(changes[2], group.Children.Single().DirectChange);
    Check.Equal(nameof(Charge.Amount), Check.Is<PathSegment.Member>(changes[2].Path.LastSegment).Id);
    Check.Same(Check.Is<Change.Removed>(changes[3]), charges.Children[2].DirectChange);
}

static FieldSchema<FastBatch> FastSchema()
{
    var row = FieldSchema<FastRow>.Define(fields => fields.Scalar(new("Amount"), value => value.Amount));
    return FieldSchema<FastBatch>.Define(fields => fields.Repeat(new("Rows"), batch => batch.Rows, row));
}

static void TypedValueVisit()
{
    var schema = FastSchema();
    var input = new FastBatch(new FastRow[] { new(10), new(20) });
    var total = new ValueTotal();
    Check.True(schema.VisitStructure(input, ref total));
    Check.Equal(30, total.Sum);
    Check.Equal(2, total.Count);
    Check.Equal(1, input.Rows[0].Reads);
    Check.Equal(1, input.Rows[1].Reads);
    var stop = new ValueTotal { StopAfter = 1 };
    Check.False(schema.VisitStructure(input, ref stop));
    Check.Equal(1, stop.Count);
    Check.Equal(10, stop.Sum, "停止時にも構造体の受け手へ書き戻す");
    Check.Equal(2, input.Rows[0].Reads);
    Check.Equal(1, input.Rows[1].Reads, "停止した先のGetterを読まない");
}

static void TypedChangeFailure()
{
    var schema = FastSchema();
    var before = new FastBatch(new FastRow[] { new(10), new(20) });
    var after = new FastBatch(new FastRow[] { new(11), new(21) });
    var failure = new InvalidOperationException("visitor failure");
    var counter = new ChangeTotal { Failure = failure };
    Check.Same(failure, Check.Throws<InvalidOperationException>(() => schema.VisitChanges(before, after, ref counter)));
    Check.Equal(1, counter.Count, "例外時にも通知済みの集計結果を返す");
    Check.Equal(1, before.Rows[0].Reads);
    Check.Equal(0, before.Rows[1].Reads);
    Check.Equal(0, after.Rows[1].Reads);
    var completed = new ChangeTotal();
    Check.True(schema.VisitChanges(before, after, ref completed));
    Check.Equal(2, completed.Count);
    Check.Equal(2, before.Rows[0].Reads);
    Check.Equal(1, before.Rows[1].Reads);
}

static void TypedCustomPolicy()
{
    var schema = FastSchema();
    var comparer = new ModuloComparer();
    var builder = StructureConfiguration.CreateBuilder();
    builder.For<int>().Equality(comparer);
    var visitor = new ChangeTotal();
    var before = new FastBatch(new FastRow[] { new(10), new(20) });
    var after = new FastBatch(new FastRow[] { new(20), new(21) });
    Check.True(schema.VisitChanges(before, after, ref visitor, builder.Build()));
    Check.Equal(1, visitor.Count);
    Check.Equal(2, comparer.Calls);
    Check.Equal(1, before.Rows[0].Reads);
    Check.Equal(1, before.Rows[1].Reads);
}

internal sealed class Probe(int first, int last, bool failLast = false)
{
    private int firstReads, lastReads;
    public int A { get { Interlocked.Increment(ref firstReads); return first; } }
    public int Z
    {
        get
        {
            Interlocked.Increment(ref lastReads);
            return failLast ? throw new InvalidOperationException("late getter failure") : last;
        }
    }
    internal int FirstReads() => firstReads;
    internal int LastReads() => lastReads;
    internal int ReadCount() => firstReads + lastReads;
}

internal sealed class Row(int a, double b)
{
    private int aReads, bReads;
    public int A { get { Interlocked.Increment(ref aReads); return a; } }
    public double B { get { Interlocked.Increment(ref bReads); return b; } }
    internal int AReads() => aReads;
    internal int BReads() => bReads;
}
internal sealed record RowBatch(IReadOnlyList<Row> Rows);
internal sealed record ProbeBatch(IReadOnlyList<Probe> Rows);
internal sealed class ConcurrentIntComparer : IEqualityComparer<int>
{
    internal int Calls;
    public bool Equals(int left, int right) { Interlocked.Increment(ref Calls); return left == right; }
    public int GetHashCode(int value) => value;
}
internal sealed class ThrowingIntComparer(InvalidOperationException failure) : IEqualityComparer<int>
{
    internal int Calls;
    public bool Equals(int left, int right) { Interlocked.Increment(ref Calls); throw failure; }
    public int GetHashCode(int value) => value;
}
internal sealed class ModuloComparer : IEqualityComparer<int>
{
    internal int Calls;
    public bool Equals(int left, int right) { Calls++; return left % 10 == right % 10; }
    public int GetHashCode(int value) => value % 10;
}
internal sealed class KeyRow(string id, int price)
{
    private int keyReads, priceReads;
    public string Id { get { Interlocked.Increment(ref keyReads); return id; } }
    public int Price { get { Interlocked.Increment(ref priceReads); return price; } }
    internal int KeyReads() => keyReads;
    internal int PriceReads() => priceReads;
}
internal sealed record KeyBatch(IReadOnlyList<KeyRow> Rows);
internal sealed record Amount(IReadOnlyList<double> Values);
internal sealed record Invoice(Order[] Orders);
internal sealed record Order(int[] Amounts, Charge[] Charges);
internal sealed record Charge(int Amount);
internal sealed class FastRow(int amount)
{
    internal int Reads;
    internal int Amount { get { Reads++; return amount; } }
}
internal sealed record FastBatch(IReadOnlyList<FastRow> Rows);

internal struct ValueTotal : IValueVisitor
{
    internal int Count, Sum, StopAfter;
    public bool Value<T>(in VisitPath path, T value)
    {
        Check.Equal(typeof(int), typeof(T));
        Count++;
        Sum += Unsafe.As<T, int>(ref value);
        return StopAfter == 0 || Count < StopAfter;
    }
}

internal struct ChangeTotal : IChangeVisitor
{
    internal int Count;
    internal Exception? Failure;
    public bool Modified<T>(in VisitPath path, T before, T after)
    {
        Count++;
        if (Failure is not null) throw Failure;
        return true;
    }
    public bool Structural(Change change)
        => throw new InvalidOperationException("この入力では構造変更を通知しない");
}

internal static class Check
{
    internal static void True(bool value, string? message = null)
    { if (!value) throw new InvalidOperationException(message ?? "Expected true."); }
    internal static void False(bool value, string? message = null) => True(!value, message ?? "Expected false.");
    internal static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{message ?? "Values differ."} Expected={expected}; Actual={actual}");
    }
    internal static void Same(object? expected, object? actual)
        => True(ReferenceEquals(expected, actual), "Expected the same retained instance.");
    internal static T Is<T>(object? value)
        => value is T typed ? typed : throw new InvalidOperationException($"Expected {typeof(T)}, got {value?.GetType()}.");
    internal static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    internal static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual)
        => True(expected.SequenceEqual(actual), "Sequences differ.");
}
