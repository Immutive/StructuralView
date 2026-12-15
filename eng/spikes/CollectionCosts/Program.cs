using System.Diagnostics;
using Immutive.StructuralView;

const int size = 512;
var prices = Enumerable.Range(1, size).Select(i => (decimal)i).ToArray();
var route = args[1];
switch (args[0])
{
    case "array":
        Measure<ArrayOrder, decimal[], decimal>(new(prices), () =>
            ArrayOrder.StructureSchema.Select(ArrayOrder.StructureFields.Items.All()));
        break;
    case "list":
        Measure<ListOrder, IReadOnlyList<decimal>, decimal>(new(prices.ToList()), () =>
            ListOrder.StructureSchema.Select(ListOrder.StructureFields.Items.All()));
        break;
    case "dictionary" when route == "reflection":
        Read(new Model<Dictionary<string, decimal>>(prices.ToDictionary(p => p.ToString())),
            () => Reflect<Model<Dictionary<string, decimal>>, decimal>());
        break;
    case "set" when route == "reflection":
        Read(new Model<HashSet<string>>(prices.Select(p => p.ToString()).ToHashSet()),
            () => Reflect<Model<HashSet<string>>, string>());
        break;
    default: throw new ArgumentException();
}

void Measure<T, TCollection, TValue>(T input, Func<StructureSchema<T>> generated)
    where T : Model<TCollection> where TCollection : IReadOnlyList<TValue>
{
    Read(input, route switch
    {
        "generated" => generated,
        "explicit" => () =>
        {
            StructureRepeat<T, TValue> rows = null!;
            var schema = StructureSchema.Define<T>("order", b =>
            {
                b.Scalar("Hidden", x => x.Hidden);
                rows = b.RepeatValues<TCollection, TValue>("Items", x => x.Items);
            });
            return schema.Select(rows.All().Get(rows.Element.GetField<TValue>()));
        },
        "reflection" => Reflect<T, TValue>,
        _ => throw new ArgumentException()
    });
}

static StructureSchema<T> Reflect<T, TValue>()
{
    var schema = StructureSchema.From<T>("order");
    var rows = schema.GetRepeat<TValue>("Items");
    return schema.Select(rows.All().Get(rows.Element.GetField<TValue>()));
}

static void Read<T>(T input, Func<StructureSchema<T>> define) where T : Counts
{
    long start = GC.GetAllocatedBytesForCurrentThread();
    long time = Stopwatch.GetTimestamp();
    var selected = define();
    long micros = Stopwatch.GetElapsedTime(time).Ticks / 10;
    long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
    if (input.Selected != 0 || input.Other != 0) throw new InvalidOperationException("定義中の取得");
    long full = Allocated(false), first = Allocated(true);
    // 件数だけ同じ別の値を測らないよう、計測後に内容も検査する。列挙順は問わない。
    input.Selected = 0;
    var values = selected.Read(input).Values.Select(v => int.Parse(v.Value!.ToString()!));
    if (!values.Order().SequenceEqual(Enumerable.Range(1, size)) || input.Selected != 1 || input.Other != 0)
        throw new InvalidOperationException("入力内容の不一致");
    Console.WriteLine($"{micros} {bytes} {full} {first} {input.Other}");

    long Allocated(bool stop)
    {
        long[] samples = new long[7];
        for (int i = -3; i < samples.Length; i++)
        {
            input.Selected = 0;
            var counter = new Counter(stop);
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool complete = selected.VisitValues(input, ref counter);
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            if (complete == stop || counter.Count != (stop ? 1 : size) || input.Selected != 1 || input.Other != 0)
                throw new InvalidOperationException("通知件数または取得回数の不一致");
            if (i >= 0) samples[i] = used;
        }
        Array.Sort(samples);
        return samples[samples.Length / 2];
    }
}

internal struct Counter(bool stop) : IStructureValueVisitor
{
    internal int Count;
    public bool Value<TValue>(in StructureVisitPath path, TValue value)
    {
        Count++;
        return !stop;
    }
}

internal class Counts
{
    internal int Selected;
    internal int Other;
}

internal class Model<T>(T items) : Counts
{
    public T Items { get { Selected++; return items; } }
    public int Hidden { get { Other++; return -1; } }
}

[GenerateStructureSchema("order")]
internal sealed class ArrayOrder(decimal[] items) : Model<decimal[]>(items);
[GenerateStructureSchema("order")]
internal sealed class ListOrder(IReadOnlyList<decimal> items) : Model<IReadOnlyList<decimal>>(items);
