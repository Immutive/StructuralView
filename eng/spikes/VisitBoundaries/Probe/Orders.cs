using Immutive.StructuralView;

[GenerateStructureSchema("batch")]
internal sealed record Batch(Line[] Lines);

internal sealed class Line(int id, double price, double weight)
{
    public int Id { get { Count(0); return id; } }
    public double Price { get { Count(1); return price; } }
    public double Weight { get { Count(2); return weight; } }

    internal static readonly int[] Reads = new int[3];
    [System.Diagnostics.Conditional("COUNT_READS")]
    private static void Count(int i) => Reads[i]++;
}

public static class Orders
{
    private static Batch Input(bool changed) => new(Enumerable.Range(0, 10_000)
        .Select(i => new Line(i, i + 0.5 + (changed && i % 10 == 0 ? 1 : 0), 2 * i)).ToArray());

#if COUNT_READS
    public static bool Tracked => true;
#else
    public static bool Tracked => false;
#endif

    public static Func<int> Bind(string scenario, bool changes, bool first)
    {
        var before = Input(false);
        var after = Input(true);
        var schema = Batch.StructureSchema;
        var lines = Batch.StructureFields.Lines;
        int count = changes ? 1_000 : 30_000;
        double sum = changes ? 1_000 : 199_985_000;
        switch (scenario)
        {
            case "position": break;
            case "key":
                schema = schema.WithKey(lines.Source, lines.Id);
                break;
            case "custom":
                var equal = EqualityComparer<double>.Create((a, b) => Math.Floor(a) == Math.Floor(b));
                schema = schema.Transform(lines, element => element.WithComparer(lines.Price, equal));
                break;
            case "select":
                schema = schema.Select(lines.All().Price);
                if (!changes) (count, sum) = (10_000, 50_000_000);
                break;
            case "extend":
                schema = schema.Extend(lines.Source, "copy", b => b.Scalar("PriceAgain", x => x.Price));
                count += changes ? 1_000 : 10_000;
                sum += changes ? 1_000 : 50_000_000;
                break;
            case "null":
                // 2 番目の要素から通常の走査になる。null の通知は 1 件として数える。
                before.Lines[1] = after.Lines[1] = null!;
                if (!changes) (count, sum) = (29_998, sum - 4.5);
                break;
            default: throw new ArgumentException(scenario);
        }

        if (first) (count, sum) = (1, changes ? 1 : scenario == "select" ? 0.5 : 0);
        return () =>
        {
            var total = new Total(first);
            bool done = changes
                ? schema.VisitChanges(before, after, ref total)
                : schema.VisitValues(before, ref total);
            if (done == first || total.Count != count || total.Sum != sum)
                throw new InvalidOperationException($"{scenario}/{changes}/{first} {done} {total.Count} {total.Sum}");
            return total.Count;
        };
    }

    public static string Verify(string scenario, bool changes, bool first)
    {
        var run = Bind(scenario, changes, first);
        Array.Clear(Line.Reads);
        var count = run();
        return $"{count}\t{string.Join('\t', Line.Reads)}";
    }

    private struct Total(bool stop) : IStructureValueVisitor, IStructureChangeVisitor
    {
        internal int Count;
        internal double Sum;
        public bool Enter(in StructureVisitPath path, StructureGroupKind kind) => true;
        public bool Leave(in StructureVisitPath path, StructureGroupKind kind) => true;
        public bool Value<T>(in StructureVisitPath path, T value)
        {
            Count++;
            if (typeof(T) == typeof(int)) Sum += (int)(object)value!;
            else if (typeof(T) == typeof(double)) Sum += (double)(object)value!;
            else if (value is not null) throw new InvalidOperationException();
            return !stop;
        }

        public bool Modified<T>(in StructureVisitPath path, T before, T after)
        {
            Count++;
            Sum += (double)(object)after! - (double)(object)before!;
            return !stop;
        }

        public bool Structural(StructureChange change) => throw new InvalidOperationException(change.Path.ToString());
    }
}
