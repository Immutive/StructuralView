using OrderExample;
using Immutive.StructuralView;

// 注文例の入力をそのまま使い、公開プロパティごとに評価回数を記録する。
[GenerateStructureSchema("order")]
internal sealed class ObservedOrder(Order source)
{
    public ObservedShipping Shipping { get; } = new(source.Shipping);
    public IReadOnlyList<ObservedLine> Lines { get; } = source.Lines.Select(x => new ObservedLine(x)).ToArray();

    internal static StructureSchema<ObservedOrder> Define(bool keyed = true)
    {
        var shipping = StructureSchema.Define<ObservedShipping>("shipping", b => b.Scalar("Cost", x => x.Cost));
        Func<ObservedLine, int> id = x => x.Id;
        var line = StructureSchema.Define<ObservedLine>("line", b =>
        {
            b.Scalar("Id", id);
            b.Scalar("UnitPrice", x => x.UnitPrice);
            b.Scalar("Subtotal", x => x.Subtotal);
        });
        return StructureSchema.Define<ObservedOrder>("order", b =>
        {
            b.Group("Shipping", x => x.Shipping, shipping);
            if (keyed) b.Repeat("Lines", x => x.Lines, id, line);
            else b.Repeat("Lines", x => x.Lines, line);
        });
    }
}

internal sealed class ObservedShipping(ShippingOptions source)
{
    internal int CostReads;
    public decimal Cost { get { Interlocked.Increment(ref CostReads); return source.Cost; } }
}

internal sealed class ObservedLine(Line source)
{
    internal int KeyReads;
    internal int PriceReads;
    internal int SubtotalReads;

    [StructureSchemaKey]
    public int Id { get { Interlocked.Increment(ref KeyReads); return source.Id; } }
    public decimal UnitPrice { get { Interlocked.Increment(ref PriceReads); return source.UnitPrice; } }
    public decimal Subtotal { get { Interlocked.Increment(ref SubtotalReads); return source.Subtotal; } }
}
