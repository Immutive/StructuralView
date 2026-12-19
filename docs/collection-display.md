# Choose separate keys and labels for elements

[日本語](collection-display.ja.md) · [All guides](README.md)

To show a readable name while keeping a stable identifier, match elements by key and set their labels for display. [Choose a matching key](keys.md) if the collection can change order.

Run the first example as `Program.cs` in a [console app with the package](quick-start.md). Each line shows the product, original key and amount.

This snippet uses [the Cart and CartItem models from the runnable example](../tests/DisplayContracts/CollectionDisplay.cs). The line for product ID 11 has the display name A. Even when the name or order changes, `GetSourcePath()` gives you the original ID.

```csharp
using Immutive.StructuralView;
using System.ComponentModel.DataAnnotations;

var model = new Cart([new(11, "A", 10m), new(22, "B", 20m)], new() { ["A"] = 3 });
var lines = Cart.StructureFields.Lines;
var style = new StructureStyle()
    .WithMember(lines.Source, new()
    {
        DisplayKey = StructureDisplayKey.FromMember(lines.Source, lines.Product)
    })
    // The product name stays in the line heading, so hide its separate field.
    // 商品名は明細の見出しに残るため、独立した項目は隠す。
    .WithMember(lines.Product, new() { Hidden = true })
    .WithMember(lines.Amount, new() { UseDefaultFormat = false });

var screen = Cart.StructureSchema.Read(model).ForDisplay(style);
foreach (var item in screen.Root!.Children.First().Children)
{
    var amount = item.Children.Single(c => c.Name == "金額");
    Console.WriteLine($"{item.Name} / {item.GetSourcePath()[1].Key} / {amount.Text}");
}

[GenerateStructureSchema("cart")]
internal sealed record Cart(CartItem[] Lines, Dictionary<string, int> Stock);
internal sealed record CartItem([property: StructureSchemaKey] int Id, string Product,
    [property: Display(Name = "金額"), DisplayFormat(DataFormatString = "{0:F2}")] decimal Amount);
```

```text
A / 11 / 10
B / 22 / 20
```

Try renaming B to A. The two headings now match. Keep using keys 11 and 22 to open the right record. The sample reads the first group because this model puts `Lines` first. In a configurable view use the [original path and definition](selection.md).

`FromMember` reads a direct child of the element. Here `Product` supplies the line heading, so we can hide the separate product field. Hiding the field still leaves its value visible in the display key. If selection omitted the source field, the element keeps its original name. The application must enforce access control before showing the data.

| Goal | Setting on `StructureItemStyle` |
|---|---|
| Show the ID used for matching | `DisplayKey = StructureDisplayKey.Identity` |
| Show the original position before hiding or sorting items | `DisplayKey = StructureDisplayKey.SourceIndex` |
| Renumber visible elements from zero | `DisplayKey = StructureDisplayKey.DisplayIndex` |
| Number a keyed list by display position | `CollectionDisplay = StructureCollectionDisplay.List` |
| Show each dictionary entry as a key and a value | `CollectionDisplay = StructureCollectionDisplay.Entries` |

For example, start with IDs 11 and 22 in that order and hide the first line. The remaining line has `Identity` 22, `SourceIndex` 1 and `DisplayIndex` 0.

Expanding a dictionary in the display also shows the values you read. To work with keys alone, [select `AllKeys()` before reading or comparing](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs).

In the [dictionary table example](../tests/RenderContracts/DictionaryTables.cs), each key and its value share a zero-based display index. A wide table shows them in separate columns. A long table shows them on separate rows. When the price of Tea changes from 100 to 120, the wide comparison shows `Tea → Tea` and `100 → 120` on the same row.

When building a custom UI, inspect `StructureDisplayNode.Role`. For an expanded entry, the parent has role `MapEntry`, the key has role `MapKey` and the value has role `Node`. This identifies keys and values even if you change their positions or translate their names.

Use `WithType<T>` for an entire type, `WithMember` for a member of that type and `WithPath` for one location. A more specific rule takes precedence. Setting the same target again replaces its settings. Set `UseDefaultLabel`, `UseDefaultFormat` or `UseDefaultKeyFormat` to `false` to turn off that particular default. `ClearOrder = true` removes an explicit sort order.

## Format dictionary values and array elements

The next snippet uses the `Fees` model from the [runnable example](../tests/DisplayContracts/ElementStyles.cs) to create two displays from the same tree. A rule for all elements also applies to new products, so there is no need to register a format for each key.

Replace `Program.cs` with this second example. Read each output line in display order. The detailed view also prints the key.

```csharp
using Immutive.StructuralView;

var fields = Fees.StructureFields;
var plain = new StructureStyle().WithTypeFormat<int>((n, c) => n.ToString("D2", c));
var style = plain
    .WithMember(fields.Prices.Source, new StructureItemStyle
    {
        CollectionDisplay = StructureCollectionDisplay.Entries
    }.WithKeyFormat<string>((key, _) => "商品" + key))
    // Format the value 0007 independently of the key 商品A.
    // キーの「商品A」と値の「0007」を別々に書式化する。
    .WithElement(fields.Prices.Source, new StructureItemStyle()
        .WithFormat<int>((n, c) => n.ToString("D4", c)))
    .WithElement(fields.Amounts.Source, new StructureItemStyle()
        .WithFormat<int>((n, c) => n.ToString("D3", c)));

var tree = Fees.StructureSchema.Read(new Fees(
    new() { ["A"] = 7 }, [8], 9, [], new([]), new([])));
var summary = tree.ForDisplay(plain);
var details = tree.ForDisplay(style);
foreach (var view in new[] { summary, details })
    Console.WriteLine(string.Join(" / ", view.Values.Select(v => v.Text)));

[GenerateStructureSchema("fees")]
internal sealed record Fees([property: StructureSchemaMemberId("prices")] Dictionary<string, int> Prices,
    int[] Amounts, int Total, LineFee[] Charges, Charges Current, Charges Previous);
internal sealed record LineFee(int Amount);
internal sealed record Charges(int[] Amounts);
```

```text
08 / 09 / 07
008 / 09 / 商品A / 0007
```

In `summary`, product A has value `07`, the fee is `08` and the total is `09`. In `details`, the key reads `商品A` (Product A), the value reads `0007`, the fee reads `008` and the total stays `09`. An individual `WithPath` rule for a value takes precedence over `WithElement`, followed by the type format. A key format on `WithElement` takes precedence over the key format on the collection's `WithMember` rule. Use `StructureSide.Before` and `StructureSide.After` to format each side separately.

`WithElement` identifies the collection by its root type and the sequence of member IDs leading to it. A rule for `fields.Current.Amounts.Source` leaves `fields.Previous.Amounts.Source` unchanged even though they have the same type. If an element is a group, its children do not inherit the element format. Targeting a collection inside another repetition throws an exception. Use `WithPath` with the actual element location to change just part of one line.

To [export the visible values](rendering.md), keep the display tree for the screen you want to share.
