using Immutive.StructuralView;

internal sealed record Line(int Id, decimal UnitPrice, int Quantity, decimal Cost);
internal sealed record Order(Line[] Lines);

internal sealed class Input(int changed)
{
    internal const int Size = 512;
    internal Order Before { get; } = new(Enumerable.Range(0, Size).Select(i => Make(i, false)).ToArray());
    internal Order After { get; } = new(Enumerable.Range(0, Size).Select(i => Make(i, changed == Size || i % 64 == 31)).ToArray());

    private static Line Make(int i, bool change) =>
        new(i + 7, 1200m + i + (change ? 0.50m : 0m), change ? 2 : 1, 500m + i + (change ? 1m : 0m));
}

// ID は照合にだけ使う。Getter の回数は単価・数量・原価と分けて記録する。
internal sealed class Calls
{
    internal int Keys, Prices, Quantities, Costs;

    internal StructureSchema<Order> Define(bool withCost)
    {
        var line = StructureSchema.Define<Line>("line", b =>
        {
            b.Scalar(nameof(Line.UnitPrice), x => { Prices++; return x.UnitPrice; });
            b.Scalar(nameof(Line.Quantity), x => { Quantities++; return x.Quantity; });
            if (withCost) b.Scalar(nameof(Line.Cost), x => { Costs++; return x.Cost; });
        });
        return StructureSchema.Define<Order>("order", b =>
            b.Repeat(nameof(Order.Lines), x => x.Lines, x => { Keys++; return x.Id; }, line, policyId: "line-id"));
    }

    internal void Reset() => Keys = Prices = Quantities = Costs = 0;
    public override string ToString() => $"{Keys}\t{Prices}\t{Quantities}\t{Costs}";
}
