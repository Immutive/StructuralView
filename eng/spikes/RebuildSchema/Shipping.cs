using Immutive.StructuralView;

sealed record Parcel(string Destination, int Kilograms);
sealed record Tariff(int Local, int Remote, int PerKilogram);

sealed class Shipping
{
    private readonly SchemaStore<Parcel> store = new(type =>
        type == typeof(string) ? "text" : type == typeof(int) ? "int32" :
        throw new InvalidDataException("Unknown parcel value type."));
    private readonly Func<Tariff, SchemaStore<Parcel>.Step> shipping;

    internal Shipping()
    {
        store.Source("parcel-v1", () => StructureSchema.From<Parcel>("parcels"));
        shipping = store.Register<Tariff>("shipping-v1", (schema, rate) =>
        {
            if (rate.Local < 0 || rate.Remote < 0 || rate.PerKilogram < 0)
                throw new InvalidDataException("Negative shipping rate.");
            var id = FormattableString.Invariant($"shipping-v1/{rate.Local}/{rate.Remote}/{rate.PerKilogram}");
            return schema.Extend("shipping", b => b.Scalar("Fee", parcel =>
            {
                var baseFee = parcel.Destination switch
                {
                    "local" => rate.Local,
                    "remote" => rate.Remote,
                    _ => throw new InvalidDataException("Unknown destination.")
                };
                return checked(baseFee + parcel.Kilograms * rate.PerKilogram);
            }, contract: new(unitId: "JPY", calculationId: id)));
        });
    }

    internal string Save(Tariff rate)
        => store.Save("parcel-v1", s => [s.Field<int>("Fee")], shipping(rate));

    internal StructureSchema<Parcel> Restore(string json) => store.Restore(json);

    internal static void Run()
    {
        var json = new Shipping().Save(new(Local: 300, Remote: 550, PerKilogram: 50));
        var restored = new Shipping().Restore(json);
        var before = new Parcel("local", 2);
        var after = new Parcel("remote", 3);
        var change = restored.Compare(before, after).Changes.Single();
        if (restored.Read(before).Values.Single().Value is not 400 ||
            change.Kind != StructureChangeKind.Modified || change.Path[^1].MemberId != "Fee" ||
            change.Before?.Value is not 400 || change.After?.Value is not 700)
            throw new InvalidOperationException("Unexpected shipping fee.");
        Console.WriteLine("B: parcel shipping 400 -> 700");
    }
}
