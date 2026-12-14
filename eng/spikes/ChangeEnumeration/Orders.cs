using Immutive.StructuralView;

internal sealed record Line(int Id, decimal UnitPrice, int Quantity, int? Discount = null);

internal sealed record Order(Line[] Lines)
{
    internal static StructureView<Order> Define(bool includeDiscount = false)
    {
        var lines = StructureView.Define<Line>("line", b =>
        {
            b.Scalar(nameof(Line.UnitPrice), x => x.UnitPrice);
            b.Scalar(nameof(Line.Quantity), x => x.Quantity);
            if (includeDiscount) b.Scalar(nameof(Line.Discount), x => x.Discount);
        });
        return StructureView.Define<Order>("order", b => b.Repeat(nameof(Lines), x => x.Lines, x => x.Id, lines));
    }

    // 以下の対照実験では同じ位置の明細が対応済み。キー照合、経路、結果の保存は扱わない。
    internal Result Push(Order after, bool first, bool tagged)
    {
        var visitor = new Visitor(first);
        for (int i = 0; i < Lines.Length; i++)
        {
            var a = Lines[i];
            var b = after.Lines[i];
            if (a.Quantity != b.Quantity)
            {
                if (tagged) visitor.Next(new(a.Quantity, b.Quantity));
                else visitor.Modified(default, a.Quantity, b.Quantity);
                if (first) break;
            }
            if (a.UnitPrice != b.UnitPrice)
            {
                if (tagged) visitor.Next(new(a.UnitPrice, b.UnitPrice));
                else visitor.Modified(default, a.UnitPrice, b.UnitPrice);
                if (first) break;
            }
        }
        return visitor.Result;
    }

    internal IEnumerable<LineChange> Pull(Order after)
    {
        for (int i = 0; i < Lines.Length; i++)
        {
            var a = Lines[i];
            var b = after.Lines[i];
            if (a.Quantity != b.Quantity) yield return new(a.Quantity, b.Quantity);
            if (a.UnitPrice != b.UnitPrice) yield return new(a.UnitPrice, b.UnitPrice);
        }
    }

    internal IEnumerable<ChangeCase> PullCases(Order after)
    {
        for (int i = 0; i < Lines.Length; i++)
        {
            var a = Lines[i];
            var b = after.Lines[i];
            if (a.Quantity != b.Quantity) yield return new ChangeCase.Modified<int>(a.Quantity, b.Quantity);
            if (a.UnitPrice != b.UnitPrice) yield return new ChangeCase.Modified<decimal>(a.UnitPrice, b.UnitPrice);
        }
    }
}

// 実測の単価は小数点以下 2 桁以内。件数と、種類・順序・変更前後の値を反映する検査値を返す。
internal record struct Result(int Count, long Checksum)
{
    internal void Add(Kind kind, long before, long after)
    {
        Count++;
        Checksum = unchecked(((Checksum * 31 + (int)kind) * 31 + before) * 31 + after);
    }

    internal void Price(decimal before, decimal after) => Add(Kind.Price, (long)(before * 100), (long)(after * 100));
    internal void Discount(int? before, int? after) => Add(Kind.Discount, before ?? long.MinValue, after ?? long.MinValue);
}

internal struct Visitor(bool first) : IStructureChangeVisitor
{
    internal Result Result;

    public bool Modified<T>(in StructureVisitPath path, T before, T after)
    {
        if (typeof(T) == typeof(decimal)) Result.Price((decimal)(object)before!, (decimal)(object)after!);
        else if (typeof(T) == typeof(int)) Result.Add(Kind.Quantity, (int)(object)before!, (int)(object)after!);
        else if (typeof(T) == typeof(int?)) Result.Discount((int?)(object?)before, (int?)(object?)after);
        else throw new NotSupportedException();
        return !first;
    }

    public bool Structural(StructureChange change) => Next(LineChange.From(change));

    internal bool Next(LineChange change)
    {
        switch (change.Tag)
        {
            case Kind.Price:
                var price = change.Price;
                Result.Price(price.Before, price.After);
                break;
            case Kind.Quantity:
                var quantity = change.Quantity;
                Result.Add(Kind.Quantity, quantity.Before, quantity.After);
                break;
            case Kind.Discount:
                var discount = change.Discount;
                Result.Discount(discount.Before, discount.After);
                break;
            case Kind.Added: Result.Add(Kind.Added, 0, change.AddedId); break;
            case Kind.Removed: Result.Add(Kind.Removed, change.RemovedId, 0); break;
            case Kind.Reordered:
                var order = change.Order;
                Result.Add(Kind.Reordered, OrderHash(order.Before), OrderHash(order.After));
                break;
            default: throw new NotSupportedException();
        }
        return !first;
    }

    private static long OrderHash(int[] ids) => ids.Aggregate(0L, (hash, id) => unchecked(hash * 31 + id));

    internal static Result Visit(StructureView<Order> view, Order before, Order after, bool first)
    {
        var visitor = new Visitor(first);
        bool completed = view.VisitChanges(before, after, ref visitor);
        if (completed == (first && visitor.Result.Count > 0)) throw new InvalidOperationException();
        return visitor.Result;
    }

    internal static Result Read(IEnumerable<LineChange> changes, bool first)
    {
        var visitor = new Visitor(first);
        foreach (var change in changes)
            if (!visitor.Next(change)) break;
        return visitor.Result;
    }

    internal static Result Read(IEnumerable<ChangeCase> changes, bool first)
    {
        var result = new Result();
        foreach (var change in changes)
        {
            switch (change)
            {
                case ChangeCase.Modified<decimal> c: result.Price(c.Before, c.After); break;
                case ChangeCase.Modified<int> c: result.Add(Kind.Quantity, c.Before, c.After); break;
                case ChangeCase.Modified<int?> c: result.Discount(c.Before, c.After); break;
                case ChangeCase.Added c: result.Add(Kind.Added, 0, c.Id); break;
                case ChangeCase.Removed c: result.Add(Kind.Removed, c.Id, 0); break;
                case ChangeCase.Reordered c: result.Add(Kind.Reordered, OrderHash(c.Before), OrderHash(c.After)); break;
                default: throw new NotSupportedException();
            }
            if (first) break;
        }
        return result;
    }

    internal static Result Read(IEnumerable<StructureChange> changes, bool first)
    {
        var visitor = new Visitor(first);
        foreach (var change in changes)
        {
            if (change.Kind != StructureChangeKind.Modified) visitor.Structural(change);
            else
            {
                var before = change.Before!;
                var after = change.After!;
                if (before.ValueType == typeof(decimal)) visitor.Result.Price((decimal)before.Value!, (decimal)after.Value!);
                else if (before.ValueType == typeof(int)) visitor.Result.Add(Kind.Quantity, (int)before.Value!, (int)after.Value!);
                else if (before.ValueType == typeof(int?)) visitor.Result.Discount((int?)before.Value, (int?)after.Value);
                else throw new NotSupportedException();
            }
            if (first) break;
        }
        return visitor.Result;
    }
}
