# Select fields in arrays, flags and recursive types

[日本語](generated-shapes.ja.md) · [All guides](README.md)

Pick one quantity from a warehouse grid and check it together with changes to delivery options and a component. A `Part` can refer to another `Part` through an `AssemblyPlan`. Supply immutable input with finite branches. Keep arrays, dictionaries and their contents unchanged while using the results.

Use this complete `Program.cs` in [a C# 14 console app that references `Immutive.StructuralView`](package-usage.md). The [runnable checks](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs) also restore selections across generated and reflection-based definitions.

```csharp
using System;
using System.Linq;
using Immutive.StructuralView;

var before = new Inventory(
    new int[,] { { 10, 17 } },
    Delivery.Tracked | Delivery.Frozen,
    new Part(1, new AssemblyPlan(new Part(5, null))));
var after = new Inventory(
    new int[,] { { 99, 18 } },
    Delivery.Tracked,
    new Part(1, new AssemblyPlan(new Part(3, null))));

var fields = Inventory.StructureFields;
var schema = Inventory.StructureSchema;
// Compare one cell, every set bit and just the component's quantity.
// 一つの座標、すべての有効なビット、子部品の数量だけを比較します。
var selected = schema.Select(
    fields.Stock.Cells.ByCoordinate(0, 1),
    fields.Options.All(),
    fields.Product.Assembly.Component.Quantity);

var saved = selected.SaveSelection();
var restored = schema.RestoreSelection(saved);
var comparison = restored.Compare(before, after);
Console.WriteLine(comparison.Changes.Count()); // 3

[GenerateStructureSchema("inventory")]
public sealed record Inventory(int[,]? Stock, Delivery Options, Part Product);

[Flags]
public enum Delivery : sbyte
{
    Tracked = 1,
    [StructureDisplayName("冷凍")] Frozen = sbyte.MinValue
}

public sealed record Part(int Quantity, AssemblyPlan? Assembly);
public sealed record AssemblyPlan(Part Component);
```

The stock at the selected coordinate changes from 17 to 18. The component quantity drops from 5 to 3. The shipment loses the `Frozen` flag. Those are the three changes. Coordinate `(0, 0)` falls outside the selection.

The `Stock`, `Warehouse` and `Routes` types below are separate [models in the test program](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs). Use the corresponding declarations in that file when trying the other selections.

| Shape | Generated | Reflection | Explicit C# |
|---|---|---|---|
| Array or rectangular grid | Index or coordinates | Inspect the declared rank and element type | `RepeatValues` or `GridValues` for scalars |
| Dictionary or set | Scalar keys or scalar set elements | Check the input comparer when reading | `Dictionary`, `DictionaryValues` or `SetValues` |
| Value tuple with 2–7 fields on a model | `Item1` through `Item7` | Same physical fields | Register the getters and IDs you need |
| Nested lists | Select each level, outermost first | Check each collection type at runtime | Compose `Sequence` or `SequenceValues` with `Repeat` |
| Recursive model | Choose a finite path | Bound discovery with `maxDepth` | Use a bounded projection for a fixed report |

For a saved selection, check field IDs, selector order and matching rules across the [three ways to build a schema](schema-sources.md).

## Array bounds and elements

### Nested lists

For `ImmutableArray<ImmutableArray<int>>`, `List<List<int>>`, `IReadOnlyList<IReadOnlyList<int>>` and `int[][]`, each inner list is itself a repeated field. In the [inventory example](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs), `CheckNestedSequences` uses `Stock.StructureFields.Batches.ByIndex(0).All()` to select all quantities in the first batch. Use `Stock.StructureFields.Batches.ByIndex(0).ByIndex(0)` for the first quantity alone. The comparison detects a changed quantity at `$.Batches[0][0]` even if the length stays constant. A change to list capacity alone produces no differences when the contents and order stay the same.

At each positional level, use `All()` or `ByIndex(index)`. If the innermost list contains keyed lines, `Stock.StructureFields.Lines.ByIndex(0).ByKey(1).Price` selects the unit price of line 1 in the first list. Each key must be unique within its own list.

For a handwritten schema, define the inner sequence with `StructureSchema.SequenceValues<List<int>, int>("batch", out var quantities)`. Pass it to the outer `Repeat`. Use `StructureSchema.Sequence` to add another level or to define object elements.

In the [product code example](../tests/SelectionContracts/StableIds.cs), `CheckSequenceRules` assigns the stable ID `sku` to a product code, compares codes case-insensitively and displays uppercase text. Even after selecting a product by key in a nested list or restoring a saved selection, `a` and `A` compare equal and both display as `A`. To assign a field ID at a particular placement, use `WithFieldId` with `All()` at each level.

The generator supports 2 to 32 directly nested sequence levels. It matches the containing lists by position. The final elements can be scalars or non-nullable objects. Objects may carry matching keys. Use a named record at an intermediate level if the chain includes a dictionary or set, ends in a set of flags or a keyed scalar, or recurses through directly nested lists. Unsupported shapes produce `SVGEN002`.

### Rectangular arrays

A rectangular array is a group with `Shape` and `Cells`.

- `fields.Stock.Shape` gives each dimension's lower bound and length. An empty dimension keeps its bounds and `fields.Stock.Cells.All()` returns no cells.
- `ByCoordinate(-2, 5)` takes actual indices in dimension order, including negative indices where valid. The schema rejects the wrong number of indices. An out-of-range coordinate gives `Missing` and a null array gives `NullAncestor`.
- For an object cell, continue to its field, as in `Warehouse.StructureFields.Locations.Cells.ByCoordinate(0, 0, 1).Count`.

In [the grid declaration](../tests/StructuralView.ViewKeys/GridPlacement.cs), `local` connects `Network` to `Depot` and `dock` connects `Depot` to `InventoryGrid`. The `bins` field is a `StructureGrid<InventoryGrid, int>`. `bins.In(local.GroupOf(dock))` returns a `StructureGrid<Network, int>` at `Local → Dock → Units`. Choose a coordinate on that grid.

**Handwritten grids.** Build the path to the rack first. In [the inventory example](../examples/Workflows/Inventory.cs), `bins.In(local.GroupOf(dock))` selects the dock. `bins.In(dock).In(local)` throws `ArgumentException` on the second `In`. [Try inventory](https://immutive.github.io/StructuralView/playground/?workflow=inventory)

<a id="delivery-options"></a>

## Detect changes to individual flags

A `[Flags]` enum represents a set of active bits. Reading visits each set bit from low to high, including unnamed bits and the sign bit of the declared underlying type. Zero represents an empty set. For options grouped by route, `Routes.StructureFields.Stops.ByIndex(0).All()` selects the bits on the first route.

Use `fields.Options.ByKey(Delivery.Frozen)` to check one bit. You can save that selection or use `All()` to track every active bit. If v0.3.0 also needs to read the settings, [save all bits](compatibility.md#upgrade-from-v030).

To compare the options as a single value, declare `[property: StructureSchemaScalar] Delivery Options` and select `fields.Options`. Recreate saved selections when switching between a scalar and a set because the field kind changes.

In the [shipping example](../tests/StructuralView.ViewKeys/FlagSelections.cs), `Options.Both` combines tracking and cooling. Looking up `Both` as one bit returns `Missing`. An alias for tracking adds no duplicate element. As a dictionary key, `Both` identifies one entry. An ordinary enum such as `Zone` keeps the unnamed value 3 as a single value. Selecting `All()` on nullable flags yields `NullAncestor` for null and an empty set for zero.

## Match list elements by key and compare their values

A rate declared as a single value with `[StructureSchemaScalar]` can still have a matching code marked with `[StructureSchemaKey]`. In `CheckScalarKeys` in the [rates example](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs), `Basket.StructureFields.Items.ByKey(7)` selects the whole rate for code 7. Swapping the two rates produces one reorder in the full list and no changes for code 7 alone. Revising the amount produces one change to the whole rate for code 7. A dictionary containing these rates uses its own keys, and a rectangular array uses its coordinates.

## Inherited members and tuples

In [`CheckEffectiveMembers`](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs), a derived type hides the public base `Id` with `internal new Id`. Both the key getter and the value getter use the public base declaration. If the derived type has a public member with the same name or overrides a public property, the derived declaration takes precedence.

For value tuples of two to seven elements used as model members or ordinary list elements, both source generation and reflection select the actual fields `Item1`, `Item2` and so on. Select the second element of `(int A, int B) Pair` through `Entries.StructureFields.Pair.Item2`. For source generation, use a named record for dictionary values, rectangular array elements and tuples with eight or more elements. For an existing dictionary with tuple values, [specify member names and getters by hand](../tests/StructuralView.ViewKeys/NamedPrices.cs).

A type that cannot be retained, such as `Span<T>`, produces `SVGEN002` when read as a value or used as a key, even with `StructureSchemaScalar`. If you do not need that member, apply `StructureSchemaIgnore` and remove it from the matching key. See the [diagnostic and cross-assembly tests](../tests/StructuralView.GeneratorTests/Program.cs).

## Recursive branches

**A dictionary can point back to a named model.** With `[GenerateStructureSchema("branch")]`, `record Branch(Dictionary<string, Branch> Children, int Stock);` is supported. A leaf has an empty dictionary. `[GenerateStructureSchema("x")] record Model(Dictionary<int, List<int>> Items);` puts a list directly in a dictionary value and triggers `SVGEN002`. Wrap the list in a record. The model type may recur, but an input object must never point back to its ancestor. [Accepted model](../tests/ExtensionScopes/RecursiveMap.cs) · [Diagnostic cases](../tests/StructuralView.GeneratorTests/Program.cs)

A generated schema can refer to a type recursively. Each type's definition is built once. Choose how far to follow it when using the schema. A path can return to the same type through a group, a keyed sequence, dictionary values or rectangular array cells. Set an explicit depth for field enumeration, for example `GetDescendants(maxDepth: 3)`.

The [entire input must be acyclic](design.md#immutable-inputs). If a branch points back to an ancestor object, evaluating that branch throws `InvalidOperationException`. `Read` cannot check a branch your selection skips. Separate branches can share the same leaf part.

[Generator diagnostics and remedies](../src/StructuralView.Generator/README.md) · [Upgrade from v0.2.0](compatibility.md#upgrade-from-v020)

## Run the checks

Run these commands from the repository root. The [test harness](../tests/StructuralView.GeneratorTests/Program.cs) compiles the examples as independent C# programs. It checks warnings, incorrect key types, nonzero lower bounds, nulls, saving and restoring, comparison results and display.

```sh
dotnet run --project tests/StructuralView.GeneratorTests -c Release -f net10.0
dotnet run --project tests/StructuralView.GeneratorTests -c Release -f net11.0
```

If a generated field is missing, [check diagnostics in the model project](../src/StructuralView.Generator/README.md).
