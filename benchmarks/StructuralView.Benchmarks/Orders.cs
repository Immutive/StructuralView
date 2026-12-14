using Immutive.StructuralView;

[GenerateStructureSchema("order")]
internal sealed record Order(IReadOnlyList<Item> Items);

internal sealed record Item([property: StructureSchemaKey] int Id, decimal UnitPrice, int Quantity);

internal enum Pattern { None, First, Last, Sparse, All }

internal readonly record struct Delta(bool IsKey, int Row, decimal Before, decimal After)
{
    public static Delta Read(StructurePath path, object? before, object? after)
    {
        if (path.Count != 3 || path[0].MemberId != nameof(Order.Items) || path[2].MemberId != nameof(Item.UnitPrice))
            throw new InvalidOperationException($"単価の変更経路が不正です。{path}");
        var row = path[1];
        return new(row.Kind == StructurePathSegmentKind.Key, row.Index ?? (int)row.Key!, (decimal)before!, (decimal)after!);
    }

    public static Delta Read(StructureChange change)
    {
        if (change.Kind != StructureChangeKind.Modified)
            throw new InvalidOperationException($"想定外の変更です。{change.Kind}");
        return Read(change.Path, change.Before!.Value, change.After!.Value);
    }
}

internal sealed class Input
{
    internal readonly Order Before;
    internal readonly Order After;
    internal readonly List<Delta> Expected = [];
    internal readonly int RowsUntilFirst;

    internal Input(int size, Pattern pattern, bool keyed)
    {
        var left = new Item[size];
        var right = new Item[size];
        RowsUntilFirst = size;
        for (int i = 0; i < size; i++)
        {
            var item = new Item(i + 7, 1200m + i, 1);
            bool change = pattern switch
            {
                Pattern.First => i == 0,
                Pattern.Last => i == size - 1,
                Pattern.Sparse => i % 64 == 31,
                Pattern.All => true,
                _ => false
            };
            left[i] = item;
            right[i] = item with { UnitPrice = item.UnitPrice + (change ? 0.5m : 0m) };
            if (!change) continue;
            if (Expected.Count == 0) RowsUntilFirst = i + 1;
            Expected.Add(new(keyed, keyed ? item.Id : i, item.UnitPrice, right[i].UnitPrice));
        }
        Before = new(left);
        After = new(right);
    }
}

// 値の読み取りと照合用キーの読み取りを分ける。測定は単一スレッドで実行する。
internal sealed class Counters : IEqualityComparer<decimal>, IEqualityComparer<int>
{
    internal int Keys, Prices, Quantities, Comparisons;

    public bool Equals(decimal x, decimal y) { Comparisons++; return x == y; }
    public bool Equals(int x, int y) { Comparisons++; return x == y; }
    public int GetHashCode(decimal value) => value.GetHashCode();
    public int GetHashCode(int value) => value;

    internal StructureSchema<Order> Define(bool keyed, bool selected)
    {
        StructureField<Item, decimal> price = null!;
        var items = StructureSchema.Define<Item>("item", b =>
        {
            price = b.Scalar(nameof(Item.UnitPrice), x => { Prices++; return x.UnitPrice; },
                label: ui => ui.TwoLetterISOLanguageName == "ja" ? "単価" : "Unit price",
                comparer: this, format: (p, culture) => p.ToString("N2", culture));
            b.Scalar(nameof(Item.Quantity), x => { Quantities++; return x.Quantity; }, comparer: this);
        });
        StructureRepeat<Order, Item> rows = null!;
        var schema = StructureSchema.Define<Order>("order", b =>
        {
            rows = keyed
                ? b.Repeat(nameof(Order.Items), x => x.Items, x => { Keys++; return x.Id; }, items)
                : b.Repeat(nameof(Order.Items), x => x.Items, items);
        });
        return selected ? schema.Select(rows.All().Get(price)) : schema;
    }

    internal void Reset() => Keys = Prices = Quantities = Comparisons = 0;
    public override string ToString() => $"{Keys}\t{Prices}\t{Quantities}\t{Comparisons}";
}

internal struct Visitor(bool stop, List<Delta>? trace = null) : IStructureChangeVisitor
{
    internal int Count;

    public bool Modified<T>(in StructureVisitPath path, T before, T after)
    {
        trace?.Add(Delta.Read(path.ToPath(), before, after));
        Count++;
        return !stop;
    }

    public bool Structural(StructureChange change) => throw new InvalidOperationException($"想定外の変更です。{change.Kind}");
}
