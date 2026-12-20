using System.Collections.Immutable;
using Immutive.StructuralView;

namespace EditingDomain;

[GenerateStructureSchema("shipment"), GenerateStructureEdits]
public sealed record Shipment(DeliveryWindow Window, ImmutableArray<Parcel> Parcels, decimal Fee, string? Note);

[StructureDisplayResource(typeof(ShipmentText))]
public sealed record Parcel([property: StructureSchemaKey] int Id, decimal Price, [property: System.ComponentModel.DataAnnotations.Range(1, Parcel.MaximumQuantity)] int Quantity)
{
    public const int MaximumQuantity = 999;
    public decimal Total => Price * Quantity;
}

// Share the ordering rule between the draft and the constructor.
// 編集途中とコンストラクタで同じ前後関係の制約を使う。
[StructureDisplayResource(typeof(ShipmentText))]
public sealed partial class DeliveryWindow
{
    public int Start { get; }
    public int End { get; }
    [StructureRule(nameof(Start), nameof(End), Code = "InvalidRange", ErrorMessage = "Start must precede end.")]
    private static bool Ordered(int start, int end) => start < end;
    public DeliveryWindow(int start) : this(start, checked(start + 1)) { }

    [StructureConstructor]
    public DeliveryWindow(int start, int end)
    {
        if (!Ordered(start, end)) throw new ArgumentOutOfRangeException(nameof(start));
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
[StructureDisplayResource(typeof(ShipmentText))]
public sealed record Destination(string City, string Site,
    [property: System.ComponentModel.DataAnnotations.Range(1, 99, ErrorMessage = "Choose a floor from 1 to 99.")] int Floor);

public sealed class ShipmentText;
