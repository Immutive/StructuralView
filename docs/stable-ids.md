# Restore a saved selection after moving a field

[日本語](stable-ids.ja.md) · [All guides](README.md)

An estimate stores the fee under `Delivery.Fee`. An invoice stores it under `Charges.ShippingFee`. Give the fields the same stable ID within the same schema ID to reopen a selection from the estimate on the invoice. The current definition determines the amount and the path through the input.

## Save and restore a selection

Replace `Program.cs` in a [console app with the package installed](package-usage.md). Two model types stand in for the definitions before and after an application restart.

```csharp
using System;
using System.Linq;
using Immutive.StructuralView;

var before = ShippingEstimate.StructureSchema
    .WithFieldId(ShippingEstimate.StructureFields.Delivery.Fee, "delivery-fee");
var selection = before.Select(ShippingEstimate.StructureFields.Delivery.Fee).SaveSelection();
var definition = before.ExportStructure(type => type.Name).ToJson();

var after = ShippingInvoice.StructureSchema
    .WithFieldId(ShippingInvoice.StructureFields.Charges.ShippingFee, "delivery-fee");
// Check the new parent before restoring. An ID alone cannot establish meaning.
// 同じ ID でも別の項目に変わり得るため、復元前に移動先を確かめる。
var previous = StructureDefinitionSnapshot.FromJson(definition);
var changes = previous.Compare(after.ExportStructure(type => type.Name));
var fee = changes.Single(change => change.FieldId == "delivery-fee");
if (fee is not { Kind: StructureDefinitionChangeKind.Modified,
    Before.ParentId: "auto:m:Delivery", After.ParentId: "auto:m:Charges" })
    throw new InvalidOperationException("予定していた送料の移動を確認できません。");

var selected = after.RestoreSelection(selection);
var invoice = new ShippingInvoice(new Charges(900m));
var value = selected.Read(invoice).Values.Single();
Console.WriteLine(value.Value); // 900

[GenerateStructureSchema("shipping")]
internal sealed partial record ShippingEstimate(Delivery Delivery);

[GenerateStructureSchema("shipping")]
internal sealed partial record ShippingInvoice(Charges Charges);

internal sealed record Delivery(decimal Fee);
internal sealed record Charges(decimal ShippingFee);
```

| Operation | What the program observes |
|---|---|
| Compare definitions | One `Modified` entry for `delivery-fee` moves the parent from `Delivery` to `Charges`. Removing and adding parent groups produces separate entries. |
| Restore the selection | The same field ID resolves under `Charges.ShippingFee`. |
| Read one invoice | The console prints `900`. There is only one data snapshot, so there is no count of changed amounts. |

A stable ID alone cannot establish meaning. Have your app [check the definition changes](restart.md) to decide whether a new type, unit or calculation rule is acceptable. This small example uses `type.Name`. In an application, assign distinct type IDs to distinct types.

## Choose the identifier for each job

| Purpose | Identifier | Shipping fee example |
|---|---|---|
| Identify a member within its parent | `MemberId`. For generated and reflection-based schemas, use `StructureSchemaMemberId`. For a handwritten schema, supply the name at registration. | Changes from `Fee` to `ShippingFee` |
| Identify a field when comparing definitions and saving selections | The pair `SchemaId` and field `Id`. A field ID defaults to a path-based value. Use `WithFieldId` to set it explicitly. | Keeps `shipping` and `delivery-fee` |
| Describe business meaning | `StructureFieldContract.MeaningId`. Several fields can share a meaning. | See the [migration example](../tests/SelectionContracts/MovingField.cs) for finding candidates with the same meaning. |

`WithFieldId` returns a new definition. You can still use the original handles to select fields. Inspect the new ID on the derived schema with `TryGetField("shipping", "delivery-fee", out var field)`. The previous automatic ID does not remain as an alias. If users have already saved selections, you can assign the previous `StructureFieldInfo.Id` as the stable ID at the destination.

For example, a user saved `Delivery.Fee` with its automatic ID. Assigning `delivery-fee` now would leave the saved selection unresolved. The [`MoveFee` migration example](../tests/SelectionContracts/StableIds.cs) assigns the original ID `auto:m:Delivery/m:Fee` at the new location. Reusing a retired ID for a different purpose can silently redirect old selections. [Check for ID reuse during upgrades](restart.md#audit-rules-and-field-ids-during-upgrades).

## Repeated fields and composition

- Scalars, groups and repeated fields can each have a stable ID. Use `Source` for the typed handle of a generated group or repeated field. Assigning a stable ID to a parent leaves its children's automatic IDs dependent on their paths.
- To assign an ID inside a repeat, call `All()` at each level from the outside in. [`CheckGeneratedRepeat`](../tests/SelectionContracts/StableIds.cs) uses `WithFieldId(lines.All().UnitPrice, "net-price")` to identify the unit price definition shared by all lines. When saving a selection you can still pick an individual element such as `ByKey(7)`. If the repeat itself moves, preserve its ID too. Restoration rejects changes to [element matching rules](keys.md), moves into a different repeat and changes to the type of a saved key.
- Each ID must be unique across all placements in the same schema. A declaration shared or reused recursively in several positions cannot have one stable ID. Any number of actual order lines can share a single line definition with a stable fee ID.
- Set IDs in each model's definition before calling `MapSource`, composing schemas with separate IDs or calling `Select`. A calculation model with a different schema ID can reuse a field ID. Dictionary keys and elements themselves have no named member where you could set a stable ID directly.

The [executable tests](../tests/SelectionContracts/StableIds.cs) restore selections across generated, handwritten and reflection-based schemas. They also check composition with another schema, keyed lines and preservation of the original definition, display settings and comparison rules.

```sh
dotnet run --project tests/SelectionContracts -c Release -f net10.0
```

For an application upgrade, [check the selection version and key policies](compatibility.md) too.
