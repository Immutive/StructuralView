using System.Collections.Immutable;
using Immutive.StructuralView;

namespace EditingDomain;

[GenerateStructureSchema("shipment"), GenerateStructureEdits]
public sealed record Shipment(DeliveryWindow Window, ImmutableArray<Parcel> Parcels, decimal Fee, string? Note);

public sealed record Parcel([property: StructureSchemaKey] int Id, decimal Price, int Quantity)
{
    public decimal Total => Price * Quantity;
}

// Validate the whole interval once when the candidate is built.
// 候補を作る時点で、期間全体を一度検証する。
public sealed class DeliveryWindow
{
    public int Start { get; }
    public int End { get; }
    public DeliveryWindow(int start) : this(start, checked(start + 1)) { }

    [StructureConstructor]
    public DeliveryWindow(int start, int end)
    {
        if (start >= end) throw new ArgumentOutOfRangeException(nameof(start));
        Start = start;
        End = end;
    }
}

[GenerateStructureSchema("label"), GenerateStructureEdits]
public sealed class Label
{
    private readonly string depot;
    public string Text { get; }
    public Label(string depot, string text) => (this.depot, Text) = (depot, text);
    public string Print() => depot + "/" + Text;

    // Preserve state that the schema intentionally does not expose.
    // スキーマに含めない状態も引き継ぐ。
    [StructureFactory]
    public static Label Replace(Label original, string text) => new(original.depot, text);
}

[GenerateStructureSchema("dispatch"), GenerateStructureEdits]
public sealed record Dispatch(ImmutableArray<Depot> Depots, bool Express = false, string? Carrier = null);

public sealed record Depot([property: StructureSchemaKey] int Id, ImmutableArray<Product> Products);

public sealed record Product([property: StructureSchemaKey] int Id, string Name, decimal Price, int Fee);

public enum Service { Economy, Priority }
[Flags] public enum Handling { None = 0, Fragile = 1, Upright = 2 }

[GenerateStructureSchema("delivery-options"), GenerateStructureEdits]
public sealed record DeliveryOptions(bool Insured, Service Service, DateOnly ShipDate, int? Days,
    Handling Handling);

[GenerateStructureSchema("deliveries"), GenerateStructureEdits]
public sealed record Deliveries(ImmutableArray<Delivery> Orders);

public sealed record Delivery([property: StructureSchemaKey] int Id, int Quantity, Destination ShipTo, decimal Price);
public sealed record Destination(string City, string Site, int Floor);
