# Add calculated fields without changing the model

[日本語](extensions.ja.md) · [All guides](README.md)

To add one formula, start with [`Extend` and a single `Scalar`](first-schema.md#extend-a-generated-schema). For a line with quantity 2 and price 100, `line.Quantity * line.UnitPrice` gives 200. Use a calculation model when several fields share the same input.

**Replace the entire `Program.cs` file.** The example below declares its own `Order` and `Line`. Read through `quote.Select(...)` to see how to add and pick the fields. The remaining statements check restoration and the number of conversions.

Add subtotals and totals to a quote. Paste both blocks into `Program.cs` in [a console app with the package](package-usage.md). [Run the project](../tests/TypedPricing/Program.cs) · [Select a nested value](../tests/TypedPricing/TypedViews.cs)

```csharp
using Immutive.StructuralView;

var lines = Order.StructureFields.Lines;
var calls = 0;
var quote = Order.StructureSchema.Extend(lines.Source, Pricing.StructureSchema,
    line => { calls++; return new Pricing(line); }, out var pricing);
var line7 = lines.ByKey(7);
var subtotal = pricing.Get(Pricing.StructureFields.Subtotal);
var total = pricing.Get(Pricing.StructureFields.Total);
var selected = quote.Select(line7.Quantity, line7.Get(subtotal), line7.Get(total));
var before = new Order([new(7, 2, 100m), new(8, 1, 20m)]);
var after = new Order([new(8, 1, 20m), new(7, 3, 100m)]);
_ = quote.Select(line7.Quantity).Read(before).Values.Single().Value;
if (calls != 0) throw new Exception("Unexpected calculation");
var changes = quote.RestoreSelection(selected.SaveSelection()).Compare(before, after).Changes.ToArray();
foreach (var change in changes) Console.WriteLine($"{change.Before!.Value} → {change.After!.Value}");
if (changes.Length != 3 || calls != 2) throw new Exception($"Count {changes.Length}, calls {calls}");
```

Add the model declarations at the end of the same file.

```csharp
[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);
public sealed record Line([property: StructureSchemaKey] int Id, int Quantity, decimal UnitPrice);
[GenerateStructureSchema("pricing")]
public sealed class Pricing(Line line)
{
    public decimal Subtotal => line.Quantity * line.UnitPrice;
    public decimal Total => Subtotal * 1.1m;
}
```

The comparison follows line 7 after reordering. Quantity goes from 2 to 3, subtotal from 200 to 300 and total from 220 to 330.

| Selection | Conversions |
|---|---|
| Quantity only | 0 |
| Subtotal and total | 2, one pricing object per revision |

`calls` counts conversions. Reading `Total` still multiplies again inside `Subtotal`. [Share expensive work in the pricing object](views.md#share-a-price-lookup).

## What each Get selects

In the quote example, `pricing` is the handle returned by `Extend`, and `line7` specifies a key on the original list. Reuse the original quantity request on the extended schema. Only the extended schema knows about the new totals.

- `pricing.Get(Pricing.StructureFields.Total)` picks the total in this extension.
- `line7.Get(total)` picks the line with ID 7.

[After a restart](restart.md), add the same pricing model and conversion before calling `quote.RestoreSelection`. The saved selection omits the function.

## Choose where to add fields and which input to use

[Change the extra units](https://immutive.github.io/StructuralView/playground/?workflow=pricing) from 7 to 8. Tax stays at €8 on the base service and goes from €7 to €8 on the extras. Both branches use [the same `QuoteFor(Service)` function](../examples/Workflows/Pricing.cs).

| Destination | Input | Conversion passed to `Extend` |
|---|---|---|
| Standalone service | Root service | `QuoteFor` |
| Base service group outside a repeat | Root plan | `plan => QuoteFor(plan.Base)`. A null group skips the call. |
| Extras | One service at a time | `QuoteFor` |

Passing `QuoteFor` directly to the group gives CS1503. To combine both extensions in one schema, give each a distinct ID. [Check the valid and rejected calls](../tests/StructuralView.GeneratorTests/PricingContracts.cs).

### Add scalars in bulk

| Scope | One field | [Pricing model](bulk-pricing.md) |
|---|---|---|
| Every placement of a declared type | `ExtendAll<Charge>("fees", b => …)` | `ExtendAll<Charge, Prices>(view, Calculate, out var fields)` |
| Only placements sharing a definition | `ExtendShared(shared, "fees", b => …)` | `ExtendShared(shared, view, Calculate, out var fields)` |

`ExtendAll(view, Calculate, out var fields)` cannot infer the input type from the method name alone (CS0411). Either specify both types as in [case 14](https://immutive.github.io/StructuralView/playground/?case=14) or use `(Charge c) => Calculate(c)`.

- A shared definition must be the same instance. Equal IDs and contents are insufficient. Both operations include recursive references and stop at separately composed definitions. Units and comparison rules apply across placements.
- For the parent alone, use `ExtendRoot(b => …)`. [Compare three scopes](../tests/ExtensionScopes/Program.cs).

### Before selecting fields

- Use a reusable, unselected object schema (generated, manual or reflection). Avoid duplicate member and extension IDs. [Bulk additions reserve IDs removed by `Without`](../tests/ExtensionScopes/Boundaries.cs).
- Use `Extend` per destination for a nested pricing model. `fields.Get` accepts direct scalars and scalars inside child groups. It cannot cross a repeat in the model, even with `All()`. Keep each field with the conversion that added it.
- [Extend grandchildren](../tests/ExtensionScopes/Program.cs) with `children.All().Repeat(nested)`. An outer key or index is rejected here. Finish the schema, then call `Select` to choose an element.

```sh
dotnet run --project tests/TypedPricing -c Release -f net10.0
dotnet run --project tests/ExtensionScopes -c Release -f net10.0
```

To apply the calculation in several lists, [register it for every placement of the type](bulk-pricing.md).
