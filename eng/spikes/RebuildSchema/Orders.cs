using Immutive.StructuralView;

sealed record Line(int Number, int Product, decimal Amount);
sealed class Order(params Line[] lines)
{
    internal static int Reads { get; private set; }
    public IReadOnlyList<Line> Lines { get { Reads++; return lines; } }
}

static class Orders
{
    internal static string TypeId(Type type) =>
        type == typeof(int) ? "int32" : type == typeof(decimal) ? "decimal" :
        throw new InvalidDataException("Unknown value type.");

    internal static StructureSchema<Order> Source(string match)
    {
        var source = StructureSchema.From<Order>("orders");
        var lines = source.Repeat<Line>(nameof(Order.Lines));
        var key = match switch
        {
            "line-v1" => lines.Element.Field<int>(nameof(Line.Number)),
            "product-v1" => lines.Element.Field<int>(nameof(Line.Product)),
            _ => throw new InvalidDataException("Unknown matching rule.")
        };
        return source.WithKey(lines, key, policyId: match);
    }

    internal static StructureSchema<Order> AddTax(StructureSchema<Order> schema, int percent, bool buggy)
    {
        if (percent is < 0 or > 100) throw new InvalidDataException("Invalid rate.");
        var contract = new StructureFieldContract(unitId: "JPY",
            calculationId: FormattableString.Invariant($"tax-v1/{percent}"));
        var lines = schema.Repeat<Line>(nameof(Order.Lines));
        return schema.Extend(lines, "pricing", b => b.Scalar("Tax",
            line => line.Amount * percent / (buggy ? 50m : 100m), contract: contract));
    }

    internal static StructureSelection<Order>[] SelectTax(StructureSchema<Order> schema, int key)
    {
        var lines = schema.Repeat<Line>(nameof(Order.Lines));
        return [lines.ByKey(key).Get(lines.Element.Field<decimal>("Tax"))];
    }
}
