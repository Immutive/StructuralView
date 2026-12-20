using System.ComponentModel.DataAnnotations;
using Immutive.StructuralView;

internal static class SchemaIdentity
{
    internal static void Check()
    {
        var cart = new Cart(1, [new(7, 0)]);
        foreach (var schema in new[] { Cart.StructureSchema, StructureSchema.From<Cart>("cart") })
        {
            var keyed = schema.WithKey(schema.GetRepeat<Line>("Lines"), line => line.Id);
            var issue = keyed.Validate(cart).Issues.Single();
            var path = keyed.Read(cart).Values.Single(v => v.Path.LastSegment?.MemberId == "Quantity").Path;
            if (issue.Targets.Single() != "$/Lines/7/Quantity" || !issue.Paths.Single().Equals(path))
                throw new Exception("WithKey did not supply the row identity");
            int reads = 0;
            var extended = schema.Extend(b => b.Scalar("Count", x => { reads++; return x.Lines.Length; }));
            if (extended.Validate(cart).Issues.Single().Targets.Single() != "$/Lines/0/Quantity" || reads != 0)
                throw new Exception("Virtual field changed physical validation");
        }

        var item = StructureSchema.From<Stock>("stock");
        var inventory = StructureSchema.Define<Inventory>("inventory",
            b => b.Repeat("Rows", x => x.Rows, row => row.Code, item, StringComparer.OrdinalIgnoreCase,
                policyId: "by-code"));
        var stock = new Inventory([new(1, "B", 0)]);
        var problem = inventory.Validate(stock).Issues.Single();
        var expectedPath = StructurePath.Root.AppendMember("Rows")
            .AppendKey("b", StringComparer.OrdinalIgnoreCase, "by-code").AppendMember("Quantity");
        if (problem.Targets.Single() != "$/Rows/B/Quantity" || !problem.Paths.Single().Equals(expectedPath) ||
            !inventory.Read(stock).Values.Any(v => v.Path.Equals(problem.Paths.Single())))
            throw new Exception("Builder key must override the key attribute");

        var projected = StructureSchema.Define<Line>("line", b => b.Scalar("Quantity", x => x.Quantity + 1));
        if (!projected.Validate(new(7, 0)).IsValid || projected.Validate(new(7, 99)).IsValid)
            throw new Exception("Declared scalar getter ignored");

        int maps = 0;
        var mapped = projected.MapSource<int>(quantity => { maps++; return new(7, quantity); })
            .MapSource<string>(int.Parse);
        if (mapped.Validate("99").IsValid || maps != 1)
            throw new Exception("Expected each source mapping to run once");

        var table = StructureSchema.Sequence<Stock[], Stock, string>("stocks", x => x.Code, item, out _);
        var tablePath = table.Validate(stock.Rows).Issues.Single().Paths.Single();
        if (!table.Read(stock.Rows).Values.Any(v => v.Path.Equals(tablePath)))
            throw new Exception("Root collection did not use the schema key");

        foreach (var schema in new[] { DerivedValue.StructureSchema, StructureSchema.From<DerivedValue>("derived") })
            if (schema.Validate(new(5)).Issues.Single().Targets.Single() != "$/Total")
                throw new Exception("Computed properties must still be validated");

        var boxes = new Containers(new(StringComparer.OrdinalIgnoreCase) { ["a/b~c"] = new(1, 0) },
            [new(2, 0)], new Line[,] { { new(3, 0), new(4, 0) } });
        var containers = StructureSchema.From<Containers>("containers");
        var locations = containers.Validate(boxes).Issues.SelectMany(i => i.Paths).ToHashSet();
        if (locations.Count != 4 || !locations.SetEquals(containers.Read(boxes).Values
            .Where(v => v.Path.LastSegment?.MemberId == "Quantity").Select(v => v.Path)))
            throw new Exception("Map, set and grid locations must match Read");

        var selected = Cart.StructureSchema.Select(Cart.StructureFields.Id);
        try
        {
            selected.Validate(cart);
            throw new Exception("Selection silently validated excluded fields");
        }
        catch (ArgumentException) { }
    }
}

[GenerateStructureSchema("cart")]
internal sealed record Cart(int Id, Line[] Lines);
internal sealed record Line(int Id, [property: Range(1, 99)] int Quantity);
internal sealed record Inventory(Stock[] Rows);
internal sealed record Containers(Dictionary<string, Line> Map, HashSet<Line> Set, Line[,] Grid);
internal sealed record Stock([property: StructureSchemaKey] int Id, string Code,
    [property: Range(1, 99)] int Quantity);

[GenerateStructureSchema("derived")]
internal sealed record DerivedValue(int UnitPrice)
{
    [Range(1, 9)]
    public int Total => UnitPrice * 2;
}
