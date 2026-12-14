using Immutive.StructuralView;

internal enum Kind { Price = 1, Quantity, Discount, Added, Removed, Reordered }
internal readonly record struct Modified<T>(T Before, T After);

// この注文に限った判別共用体。値型の変更ごとにオブジェクトを作らず、異なる種類の値は取り出せない。
internal readonly struct LineChange
{
    internal Kind Tag { get; }
    private readonly Modified<decimal> price;
    private readonly Modified<int> quantity;
    private readonly Modified<int?> discount;
    private readonly StructureChange? structural;

    internal LineChange(decimal before, decimal after) => (Tag, price) = (Kind.Price, new(before, after));
    internal LineChange(int before, int after) => (Tag, quantity) = (Kind.Quantity, new(before, after));
    private LineChange(int? before, int? after) => (Tag, discount) = (Kind.Discount, new(before, after));
    private LineChange(Kind kind, StructureChange change) => (Tag, structural) = (kind, change);

    internal Modified<decimal> Price => Tag == Kind.Price ? price : throw new InvalidOperationException();
    internal Modified<int> Quantity => Tag == Kind.Quantity ? quantity : throw new InvalidOperationException();
    internal Modified<int?> Discount => Tag == Kind.Discount ? discount : throw new InvalidOperationException();
    internal int AddedId => Tag == Kind.Added ? (int)structural!.Path[1].Key! : throw new InvalidOperationException();
    internal int RemovedId => Tag == Kind.Removed ? (int)structural!.Path[1].Key! : throw new InvalidOperationException();
    internal Modified<int[]> Order => Tag == Kind.Reordered
        ? new(structural!.BeforeOrder.Cast<int>().ToArray(), structural.AfterOrder.Cast<int>().ToArray())
        : throw new InvalidOperationException();

    internal static LineChange From(StructureChange change)
    {
        if (change.Kind != StructureChangeKind.Modified)
            return change.Kind switch
            {
                StructureChangeKind.Added => new(Kind.Added, change),
                StructureChangeKind.Removed => new(Kind.Removed, change),
                StructureChangeKind.Reordered => new(Kind.Reordered, change),
                _ => throw new NotSupportedException()
            };

        var before = change.Before!;
        var after = change.After!;
        // null と値の間の変更でも、ボックス化された実行時型ではなく宣言型で判別する。
        if (before.ValueType == typeof(decimal)) return new((decimal)before.Value!, (decimal)after.Value!);
        if (before.ValueType == typeof(int)) return new((int)before.Value!, (int)after.Value!);
        if (before.ValueType == typeof(int?)) return new((int?)before.Value, (int?)after.Value);
        throw new NotSupportedException();
    }

    internal static IEnumerable<LineChange> Adapt(IEnumerable<StructureChange> changes)
    {
        foreach (var change in changes) yield return From(change);
    }
}
