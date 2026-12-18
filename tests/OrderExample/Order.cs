using System.ComponentModel.DataAnnotations;
using System.Resources;

namespace OrderExample;

// この例は属性を付けた場合と付けない場合でモデルを共有する。通常のアプリでは条件分岐は不要。
// The example builds the model with and without these attributes. Applications can omit the conditional directives.
#if STRUCTURAL_VIEW
[Immutive.StructuralView.GenerateStructureSchema("orders")]
#endif
#if STRUCTURAL_EDITING
[Immutive.StructuralView.GenerateStructureEdits(Form = true)]
#endif
public sealed record Order(
    [property: Display(Name = nameof(Labels.Delivery), ResourceType = typeof(Labels))]
    ShippingOptions Shipping,
    [property: Display(Name = nameof(Labels.Lines), ResourceType = typeof(Labels))]
    IReadOnlyList<Line> Lines);

public sealed record ShippingOptions(
    [property: Display(Name = nameof(Labels.Fee), ResourceType = typeof(Labels))]
    [property: DisplayFormat(DataFormatString = "{0:N2}")]
    decimal Cost);

public sealed record Line(
#if STRUCTURAL_VIEW
    [property: Immutive.StructuralView.StructureSchemaKey]
#endif
    int Id,
    [property: Display(Name = nameof(Labels.UnitPrice), ResourceType = typeof(Labels))]
    decimal UnitPrice,
    int Quantity)
{
    [Display(Name = nameof(Labels.Subtotal), ResourceType = typeof(Labels))]
    public decimal Subtotal => UnitPrice * Quantity;
}

public static class Labels
{
    private static readonly ResourceManager Resources = new(typeof(Labels));

    public static string Lines => Resources.GetString(nameof(Lines))!;
    public static string UnitPrice => Resources.GetString(nameof(UnitPrice))!;
    public static string Subtotal => Resources.GetString(nameof(Subtotal))!;
    public static string Delivery => Resources.GetString(nameof(Delivery))!;
    public static string Fee => Resources.GetString(nameof(Fee))!;
}

internal static class OrderCase
{
    internal static Order Before() => new(new(1200m), [new(7, 100m, 1), new(8, 25m, 1)]);
    internal static Order After() => new(new(1500.5m), [new(7, 50m, 2), new(8, 40m, 1)]);

    internal static readonly (string Language, string Format, string Separator,
        string Path, string Before, string After)[] ShippingExamples =
    [
        ("ja-JP", "ja-JP", "・", "配送・送料", "1,200.00", "1,500.50"),
        ("en-US", "en-US", " / ", "Delivery / Shipping fee", "1,200.00", "1,500.50"),
        ("ja-JP", "de-DE", "・", "配送・送料", "1.200,00", "1.500,50")
    ];
}
