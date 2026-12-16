using Immutive.StructuralView;

internal readonly record struct Quantity(int Units);
internal sealed record Package(Quantity Quantity);
internal sealed record Shipment(int Id, bool Included, Package[] Packages);
internal enum Scope { Position, Key, Filter, Single }

internal sealed class Reads
{
    internal int Keys, Conditions, Packages, Quantities;
    internal void Reset() => Keys = Conditions = Packages = Quantities = 0;
}

internal sealed record Dispatch(Shipment[] Shipments)
{
    internal static Dispatch Create(bool revised) => new(Enumerable.Range(0, 512)
        .Select(i => new Shipment(i + 7, i / 32 % 2 == 0, Enumerable.Range(0, 4)
            .Select(j => new Package(new Quantity(4 * i + j + 1 + (revised && i % 32 == 0 && j == 1 ? 10 : 0))))
            .ToArray())).ToArray());

    internal static StructureSchema<Dispatch> Schema(Scope scope, Reads? counts)
    {
        // 計時する定義では、カウンターもそのための間接呼び出しも使わない。
        Func<T, V> Observe<T, V>(Func<T, V> read, Action<Reads> tick)
            => counts is null ? read : x => { tick(counts); return read(x); };

        var package = StructureSchema.Define<Package>("package", b =>
            b.Scalar("Quantity", Observe((Package x) => x.Quantity, c => c.Quantities++)));
        var shipment = StructureSchema.Define<Shipment>("shipment", b =>
        {
            b.Scalar("Included", Observe((Shipment x) => x.Included, c => c.Conditions++));
            b.Repeat("Packages", Observe((Shipment x) => x.Packages, c => c.Packages++), package);
        });
        var schema = StructureSchema.Define<Dispatch>("dispatch", b =>
        {
            if (scope == Scope.Position)
                b.Repeat("Shipments", x => x.Shipments, shipment);
            else
                b.Repeat("Shipments", x => x.Shipments, Observe((Shipment x) => x.Id, c => c.Keys++), shipment);
        });

        var shipments = schema.GetRepeat<Shipment>("Shipments");
        var targets = scope switch
        {
            Scope.Filter => shipments.Where(shipment.GetField<bool>("Included"), included => included),
            Scope.Single => shipments.ByKey(7),
            _ => shipments.All()
        };
        var packages = targets.Repeat(shipment.GetRepeat<Package>("Packages"));
        var selected = scope == Scope.Single ? packages.ByIndex(1) : packages.All();
        return schema.Select(selected.Get(package.GetField<Quantity>("Quantity")));
    }
}
