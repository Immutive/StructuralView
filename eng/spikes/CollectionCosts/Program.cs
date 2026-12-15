using System.Diagnostics;
using Immutive.StructuralView;

const int size = 512;
var prices = Enumerable.Range(1, size).Select(i => (decimal)i).ToArray();
var route = args[1];
switch (args[0])
{
    case "array":
        Measure<ArrayOrder, decimal>(new(prices),
            () => ArrayOrder.StructureSchema.Select(ArrayOrder.StructureFields.Items.All()),
            b => b.RepeatValues<decimal[], decimal>("Items", x => x.Items));
        break;
    case "list":
        Measure<ListOrder, decimal>(new(prices.ToList()),
            () => ListOrder.StructureSchema.Select(ListOrder.StructureFields.Items.All()),
            b => b.RepeatValues<IReadOnlyList<decimal>, decimal>("Items", x => x.Items));
        break;
    case "dictionary":
        Measure<DictionaryOrder, decimal>(new(prices.ToDictionary(p => p.ToString())),
            () => DictionaryOrder.StructureSchema.Select(DictionaryOrder.StructureFields.Items.All()),
            b => b.DictionaryValues<Dictionary<string, decimal>, string, decimal>("Items", x => x.Items));
        break;
    case "set":
        Measure<SetOrder, string>(new(prices.Select(p => p.ToString()).ToHashSet()),
            () => SetOrder.StructureSchema.Select(SetOrder.StructureFields.Items.All()),
            b => b.SetValues<HashSet<string>, string>("Items", x => x.Items));
        break;
    case "products":
        var calls = new Counts();
        Measure<ProductOrder, Product>(new(prices.ToDictionary(p => p.ToString(), p => new Product(p, calls))),
            () => ProductOrder.StructureSchema.Select(ProductOrder.StructureFields.Items.All().Price),
            b => b.Dictionary<Dictionary<string, Product>, string, Product>("Items", x => x.Items,
                StructureSchema.Define<Product>("product", product =>
                {
                    product.Scalar("Price", x => x.Price);
                    product.Scalar("Quantity", x => x.Quantity);
                })),
            rows => rows.All().Get(rows.Element.GetField<decimal>("Price")), calls);
        break;
    default: throw new ArgumentException();
}

void Measure<T, TValue>(T input, Func<StructureSchema<T>> generated,
    Func<StructureBuilder<T>, StructureRepeat<T, TValue>> register,
    Func<StructureRepeat<T, TValue>, StructureSelection<T>>? select = null, Counts? calls = null) where T : Counts
{
    select ??= rows => rows.All().Get(rows.Element.GetField<TValue>());
    Func<StructureSchema<T>> define = route switch
    {
        "generated" => generated,
        "explicit" => () =>
        {
            StructureRepeat<T, TValue> rows = null!;
            var schema = StructureSchema.Define<T>("order", b =>
            {
                b.Scalar("Hidden", x => x.Hidden);
                rows = register(b);
            });
            return schema.Select(select(rows));
        },
        "reflection" => () =>
        {
            var schema = StructureSchema.From<T>("order");
            return schema.Select(select(schema.GetRepeat<TValue>("Items")));
        },
        _ => throw new ArgumentException()
    };

    long start = GC.GetAllocatedBytesForCurrentThread();
    long time = Stopwatch.GetTimestamp();
    var selected = define();
    long micros = Stopwatch.GetElapsedTime(time).Ticks / 10;
    long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
    CheckReads(0);
    long full = Allocated(false), first = Allocated(true);
    // 件数だけ同じ別の値を測らないよう、計測後に内容も検査する。列挙順は問わない。
    ResetReads();
    var values = selected.Read(input).Values.Select(v => int.Parse(v.Value!.ToString()!));
    if (!values.Order().SequenceEqual(Enumerable.Range(1, size)))
        throw new InvalidOperationException("入力内容の不一致");
    CheckReads(size);
    Console.WriteLine($"{micros} {bytes} {full} {first} {input.Selected} {input.Other} {calls?.Selected ?? 0} {calls?.Other ?? 0}");

    void ResetReads()
    {
        input.Selected = 0;
        if (calls is not null) calls.Selected = 0;
    }

    void CheckReads(int count)
    {
        if (input.Selected != (count == 0 ? 0 : 1) || input.Other != 0 ||
            calls is not null && (calls.Selected != count || calls.Other != 0))
            throw new InvalidOperationException("選択項目または未選択項目の取得回数が異なります。");
    }

    long Allocated(bool stop)
    {
        long[] samples = new long[7];
        for (int i = -3; i < samples.Length; i++)
        {
            ResetReads();
            var counter = new Counter(stop);
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool complete = selected.VisitValues(input, ref counter);
            long used = GC.GetAllocatedBytesForCurrentThread() - before;
            if (complete == stop || counter.Count != (stop ? 1 : size))
                throw new InvalidOperationException("通知件数の不一致");
            CheckReads(counter.Count);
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
    public int Hidden { get { Other++; return -1; } }
}

internal class Model<T>(T items) : Counts
{
    public T Items { get { Selected++; return items; } }
}

[GenerateStructureSchema("order")]
internal sealed class ArrayOrder(decimal[] items) : Model<decimal[]>(items);
[GenerateStructureSchema("order")]
internal sealed class ListOrder(IReadOnlyList<decimal> items) : Model<IReadOnlyList<decimal>>(items);
[GenerateStructureSchema("order")]
internal sealed class DictionaryOrder(Dictionary<string, decimal> items) : Model<Dictionary<string, decimal>>(items);
[GenerateStructureSchema("order")]
internal sealed class SetOrder(HashSet<string> items) : Model<HashSet<string>>(items);
[GenerateStructureSchema("order")]
internal sealed class ProductOrder(Dictionary<string, Product> items) : Model<Dictionary<string, Product>>(items);

internal sealed class Product(decimal price, Counts calls)
{
    public decimal Price { get { calls.Selected++; return price; } }
    public int Quantity { get { calls.Other++; return -1; } }
}
