using Immutive.StructuralView;

internal static class Metadata
{
    internal static void Check()
    {
        var shared = StructureSchema.Define<Address>("address", b => b.Scalar("Zone", x => x.Zone));
        var other = StructureSchema.Define<Address>("other", b => b.Scalar("Zone", x => x.Zone));
        var source = StructureSchema.Define<Order>("orders", b =>
        {
            b.Group("Shipping", x => x.Shipping, shared);
            b.Group("Billing", x => x.Billing, shared);
            b.Group("Registered", x => x.Registered, other);
        });
        var shipping = source.GetGroup<Address>("Shipping");
        var original = new StructureFieldContract("JPY", "price-v1", "exact", "fee");
        var revised = new StructureFieldContract("USD", "price-v2", "rounded", "tax");
        StructureSchema<Order> Quote(StructureFieldContract contract) =>
            source.ExtendShared(shared, "quote", b => b.Scalar("Cost", x => x.Zone, contract: contract));
        var pair = Quote(original);
        var cost = pair.GetField<int>("Shipping", "Cost");
        Require(cost.Info.Contract == original);
        var both = pair.ExtendShared(other, "foreign", b => b.Scalar("Cost", x => x.Zone, contract: revised))
            .Extend("info", b => b.Scalar("Note", _ => "", contract: new(meaningId: "note")));
        Require(both.GetField<int>("Registered", "Cost").Info.Contract == revised);
        Require(both.GetFields().Single(x => x.MemberId == "Note").Contract?.MeaningId == "note");
        Require(both.GetDescendants().Count(x => x.Contract == original) == 2);
        Require(both.GetDescendants().Count(x => x.Contract == revised) == 1);
        _ = Save(both);
        var mapped = both.MapSource<Order>(order => order);
        Require(mapped.GetField<int>("Billing", "Cost").Info.Contract == original);
        Require(Save(mapped).Compare(Save(both)).Count == 0);
        var snapshot = Save(pair);
        var change = snapshot.Compare(Save(Quote(revised))).Single();
        Require(change is { SchemaId: "quote", FieldId: "Cost", Kind: StructureDefinitionChangeKind.Modified });
        Require(change.Before is { UnitId: "JPY", CalculationId: "price-v1", ComparisonId: "exact", MeaningId: "fee" });
        Require(change.After is { UnitId: "USD", CalculationId: "price-v2", ComparisonId: "rounded", MeaningId: "tax" });
        var semantic = snapshot.Compare(Save(Quote(new("JPY", "price-v1", "exact", "total")))).Single();
        Require(semantic.After is { UnitId: "JPY", MeaningId: "total" });
        var all = source.ExtendAll<Address>("quote", b => b.Scalar("Cost", x => x.Zone, contract: original));
        var selected = all.Select(all.GetField<int>("Registered", "Cost")).SaveSelection();
        Reject(() => both.RestoreSelection(selected));
        var added = snapshot.Compare(Save(all)).Single();
        Require(added.FieldId == all.GetField<int>("Registered", "Cost").Id);
        Require(added.After is { UnitId: "JPY", CalculationId: "price-v1", ComparisonId: "exact", MeaningId: "fee" });
        Require(Save(all).Compare(snapshot).Single().Before?.ComparisonId == "exact");
        Reject(() => pair.WithContract(cost, revised));
        Reject(() => pair.WithComparer(cost, EqualityComparer<int>.Default, "different"));
        Reject(() => pair.WithComparer(cost, EqualityComparer<int>.Default));
        var anonymous = Quote(new(unitId: "JPY"));
        var field = anonymous.GetField<int>("Shipping", "Cost");
        Reject(() => anonymous.WithComparer(field, EqualityComparer<int>.Default, "different"));
        var compared = anonymous.WithComparer(field, EqualityComparer<int>.Default);
        Require(compared.GetField<int>("Shipping", "Cost").Info.Contract?.UnitId == "JPY");
        Require(Save(compared).Compare(Save(anonymous)).Count == 0);
        var without = source.ExtendAll<Address>("quote", b => b.Scalar("Cost", x => x.Zone));
        Reject(() => without.WithContract(without.GetField<int>("Shipping", "Cost"), original));

        var local = source.Extend(shipping, "local", b => b.Scalar("Cost", _ => 5));
        Reject(() => local.ExtendShared(shared, "quote", b => b.Scalar("Cost", x => x.Zone)));
        Reject(() => pair.Extend(shipping, "local", b => b.Scalar("Cost", _ => 5)));
        Reject(() => local.ExtendAll<Address>("local", b => b.Scalar("Fee", x => x.Zone)));
        Reject(() => all.Extend(shipping, "quote", b => b.Scalar("Fee", _ => 5)));
        _ = Save(local.ExtendShared(other, "quote", b => b.Scalar("Cost", x => x.Zone)));
        foreach (var parts in new[] { Part.StructureSchema, StructureSchema.From<Part>("part") })
        {
            var children = parts.GetRepeat<Part>("Children");
            var level = children.All().Repeat(children.Element.GetRepeat<Part>("Children"));
            var specific = parts.Extend(level, "local", b => b.Scalar("Cost", _ => 5));
            var root = parts.Extend("local", b => b.Scalar("Cost", _ => 5));
            var recursive = parts.ExtendAll<Part>("quote", b => b.Scalar("Cost", p => p.Quantity, contract: original));
            Reject(() => specific.ExtendAll<Part>("quote", b => b.Scalar("Cost", p => p.Quantity)));
            Reject(() => root.ExtendAll<Part>("quote", b => b.Scalar("Cost", p => p.Quantity)));
            Reject(() => recursive.Extend(level, "local", b => b.Scalar("Cost", _ => 5)));
            Reject(() => recursive.Extend("local", b => b.Scalar("Cost", _ => 5)));
            Require(recursive.GetDescendants(maxDepth: 6).Count(f => f.Contract == original) >= 3);
            Require(recursive.GetField<int>("Cost").Info.Contract == original);
            _ = Save(recursive);
        }
    }

    private static StructureDefinitionSnapshot Save<T>(StructureSchema<T> schema)
    {
        var snapshot = schema.ExportStructure(t => t.Name);
        var restored = StructureDefinitionSnapshot.FromJson(snapshot.ToJson());
        Require(snapshot.Compare(restored).Count == 0);
        return restored;
    }

    private static void Require(bool ok, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ok))] string? test = null)
    {
        if (!ok) throw new Exception(test);
    }

    private static void Reject(Action action, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(action))] string? test = null)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new Exception("Expected ArgumentException: " + test);
    }
}
