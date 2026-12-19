# Follow the same element after reordering

[日本語](keys.ja.md) · [All guides](README.md)

The first line moves to the end. Its unit price falls from 100 to 50. Which price will you see after the move?

| Follow | Selector | Line ID | Unit price |
|---|---|---|---|
| The same line | `ByKey(7)` | 7 → 7 | 100 → 50 |
| The first position | `ByIndex(0)` | 7 → 8 | 100 → 20 |

[Change the price in the Playground](https://immutive.github.io/StructuralView/playground/?case=48&value=50)

Choose the matching rule when you define the list. A keyed list rejects `ByIndex(0)`.

<details>
<summary>Run the order, dictionary and array checks locally</summary>

[Models, selections, saved settings and assertions](../tests/StructuralView.ViewKeys/Program.cs)

```sh
dotnet run --project tests/StructuralView.ViewKeys -c Release -f net10.0
```

</details>

## Choose how to match elements

- If you control the model and always use the ID, put the [`StructureSchemaKey` attribute](../tests/OrderExample/Order.cs) on the line ID.
- If an existing schema matches by position and only some views need the ID, derive a new schema with `WithKey`.
- If you are defining the list yourself, [pass a key selector to `Repeat`](views.md#use-a-model-without-attributes).

<a id="declare-the-line-key-with-an-attribute"></a>

## Declare a matching key with an attribute

Put `[GenerateStructureSchema("orders")]` on the order and `[property: StructureSchemaKey]` on the line's `Id`. Use a unique ID for each line in the order.

```csharp
[GenerateStructureSchema("orders")]
public sealed record Order([property: StructureDisplayName("明細")] Line[] Lines);

public sealed record Line(
    [property: StructureSchemaKey] int Id,
    [property: StructureSchemaMemberId("price"), StructureDisplayName("単価")] decimal UnitPrice);
```

Now `Order.StructureFields.Lines.ByKey(7).UnitPrice` selects the price of line 7. `StructureSchemaMemberId` sets the field ID and `StructureDisplayName` supplies the label. [Run the full Program.cs in the matching tutorial](package-usage.md#select-a-line-by-id) to see the comparison.

<a id="set-a-key-on-a-generated-order-schema"></a>

## Set a key on a generated schema

The [sample order](../tests/StructuralView.ViewKeys/Program.cs) has shipping and a list of lines at the root. Each line has an ID and a price. The generated schema starts without a key.

```csharp
var fields = Order.StructureFields;
var generated = Order.StructureSchema;
var byId = generated.WithKey(fields.Lines.Source, fields.Lines.Id, policyId: "line-id");
var lines = byId.GetRepeat(fields.Lines.Source);
var chosen = byId.Select(fields.Shipping, lines.ByKey(7).Get(fields.Lines.Price));
var before = new Order([new(7, 100), new(8, 20)], 500);
var after = new Order([new(8, 20), new(7, 50)], 500);
Assert(chosen.Compare(before, after).Changes.Single().After!.Value is 50, "price by ID");
var saved = chosen.SaveSelection();
```

`fields.Lines.Source` identifies the list in the original definition. `byId.GetRepeat(...)` provides a handle for the same list with the new matching rule. You can still select shipping with its original handle. The [example program](../tests/StructuralView.ViewKeys/Program.cs) defines the `Assert` helper.

| Operation | Result |
|---|---|
| Read the first line with the original schema | Line 8 after reordering |
| `byId.Compare(before, after)` | A reorder and a price change on line 7 |
| `chosen.Compare(before, after)` | One price change from 100 to 50. Shipping stays the same. |

Use `WithKey` on a positional list of objects directly under the root. Set the key before composing schemas with `Extend` or `MapSource` and before calling `Select`. Passing an already keyed list or a nested list directly throws an exception. For self-referential lists, declare the key when defining the list. `WithKey` does not support self-references.

If a scalar field directly on the element supplies the key, the library can reuse the value it read for matching when you request that field. For a computed key, pass a function such as `line => ...` in place of the field. Reads inside that function are independent of reads for individual fields. Use non-null keys that are unique within the list under the chosen comparer. For example, `A` and `a` in the same list would be duplicates under a case-insensitive comparer.

The [order with discounts and fees](../tests/StructuralView.ViewKeys/OrderFlow.cs) follows line 7 by ID and selects a fee inside that line by position. Save the selection including calculated tax and reuse it across generated and reflection-based schemas.

## Match codes with different spellings

The same technique works for [models without attributes](views.md#use-a-model-without-attributes). In the [example with `CheckPolicyChange`](../tests/StructuralView.ViewKeys/Program.cs), `Invoice` contains a list called `Lines`. The `Code` field of each `CodeLine` supplies the key.

```csharp
var source = StructureSchema.From<Invoice>("invoice");
var originalRows = source.GetRepeat<CodeLine>("Lines");
var code = originalRows.Element.GetField<string>("Code");
var exact = source.WithKey(originalRows, code, StringComparer.Ordinal, "exact");
var ignore = source.WithKey(originalRows, code, StringComparer.OrdinalIgnoreCase, "ignore-case");
```

Suppose the only line has code `a`. With `ByKey("A")`, `exact` returns `Missing` and `ignore` finds the line. Giving the two matching rules distinct `policyId` values makes the difference detectable on restore. Configure equality for values such as prices, display language and formats separately.

For example, select only `ByKey("A")` and its price. Given code `a` priced at 100 before and 120 after, `ignore` finds one modified price. With `exact`, the requested key is missing on both sides. Neither price is read.

<a id="look-up-prices-and-shipping-eligibility-by-product-code"></a>

## Look up entries in dictionaries and sets

The [stock example](../examples/OrderReview/Stock.cs) selects product A's list price and sale price, plus the set of product codes eligible for shipping. The code changed from `A` to `a`. Both dictionaries and the set use `StringComparer.OrdinalIgnoreCase`, so the two codes match the same product.

Set `var fields = Stock.StructureFields;` and pass the three selections below to `Stock.StructureSchema.Select(...)`.

| Field | Generated selection | Before | After | Result |
|---|---|---|---|---|
| List prices, `Dictionary<string, decimal>` | `fields.Prices.ByKey("A")` | 100 | 100 | Unchanged |
| Sale price in the `Dictionary<string, Product>` catalog | `fields.Products.ByKey("A").Price` | 90 | 80 | One change |
| Eligible codes, `HashSet<string>` | `fields.Codes.All()` | A | a | One spelling change |

For dictionaries, StructuralView matches products by key and then compares the selected values. The stock count also changed from 10 to 9. Its getter is skipped because the selection omits it. In the set, the code itself is the value. After matching the elements, the comparison detects the spelling change. The paths preserve `A` before and `a` after.

### Select elements and check supported types

- Use `fields.Products.All().Price` for all sale prices and `fields.Codes.ByKey("A")` for product A alone in the eligible set. Filter values or formatted text with `Where` or `WhereDisplayValue`. Dictionaries and sets have no positional `ByIndex` selector.
- The generator supports `IReadOnlyDictionary<TKey, TValue>` and `IReadOnlySet<T>`, including implementations such as `Dictionary<TKey, TValue>` and `HashSet<T>`. Dictionary keys must be non-nullable scalars. Values can be scalars or non-nullable objects. Set elements must be scalars. Diagnostic `SVGEN002` covers unsupported shapes including sets of objects, and dictionaries with direct list or tuple values.
- At runtime the input supplies the key comparer. A custom implementation whose comparer cannot be determined, or an unsupported sort order, causes `NotSupportedException`. For example, use `StringComparer.Ordinal` or `StringComparer.OrdinalIgnoreCase` with `SortedDictionary<string, decimal>`.
- In a handwritten schema, use `DictionaryValues` for list prices, `Dictionary` with a product schema for the catalog and `SetValues` for the eligible codes. With reflection, start from `StructureSchema.From<Stock>("stock")` and use handles such as `GetRepeat<Product>("Products")`.
- You can save and restore `All()` and `ByKey` with string, `Guid`, enum or signed or unsigned 8-, 16-, 32- or 64-bit integer keys. Saving a null key or a selection containing a predicate throws `NotSupportedException`. The input supplies dictionary and set comparers, so the selection JSON omits them.

**A dictionary can point back to a named model.** With `[GenerateStructureSchema("branch")]`, `record Branch(Dictionary<string, Branch> Children, int Stock);` is supported. A leaf has an empty dictionary. `[GenerateStructureSchema("x")] record Model(Dictionary<int, List<int>> Items);` puts a list directly in a dictionary value and triggers `SVGEN002`. Wrap the list in a record. The model type may recur, but an input object must never point back to its ancestor. [Accepted model](../tests/ExtensionScopes/RecursiveMap.cs) · [Diagnostic cases](../tests/StructuralView.GeneratorTests/Program.cs)

### Check key presence and matching rules

The [collection tests](../tests/StructuralView.ViewKeys/CollectionKeys.cs) include a price list that permits null prices. They check that generated, handwritten and reflection-based definitions give the same results.

| Operation | Read or comparison result |
|---|---|
| Reverse insertion order in a `Dictionary` | Unchanged |
| Reorder a, b to b, a in an `OrderedDictionary` | One `Reordered` change for the whole dictionary, keys alone or values alone. No change if only a is selected. |
| A product code exists but the price is undecided | `Present` with value `null` |
| The price list lacks the requested code | `Missing` |
| Change `A` to `a` under case-sensitive `Ordinal` matching | One removal and one addition when comparing the whole dictionary or set |
| Keep the contents but use `Ordinal` on one side and `OrdinalIgnoreCase` on the other | Each affected collection changes as a whole |

To use the same custom comparer on both sides, share one instance. Key matching enumerates all dictionary entries. Selecting only product A's sale price skips the sale price getters of other products. For ordinary dictionaries and sets, specify the display order in your application if it matters. Enumeration order does not guarantee display order.

The [ordered dictionary example](../tests/ChangeReuse/CollectionSemantics.cs) uses `IReadOnlyDictionary<TKey, TValue>` as the declared type. When the actual input is an `OrderedDictionary<TKey, TValue>`, the comparison checks the relative order of keys retained on both sides. Changing x, a, b to a, y, b removes x and adds y. Changing to b, y, a also reorders a and b. Switching between ordinary and ordered dictionaries changes the [kind of group](../tests/ChangeReuse/TreeNavigation.cs).

## Restore a saved selection

If the selection includes calculated fields, read the [restart and migration guide](restart.md). A selection can still resolve after the value type or calculation has changed.

Save the JSON returned by `SaveSelection()`. Pass it to `RestoreSelection(json)` on the schema before selection. In the order example, call `byId.RestoreSelection(saved)`. The positional schema `generated` cannot restore the second request. Before reading any input, the library checks the schema ID, fields and following conditions.

| Saved and current settings | Outcome |
|---|---|
| Same matching method and policy ID | Restores if the field exists. `ByKey` also checks that the saved key is usable. |
| Switch between positional and keyed matching | Rejected, even for `All()` |
| Add, remove or change a policy ID | Rejected. Select the field again under the new rule. |
| Both policy IDs unspecified | Restores if the matching method agrees. Function semantics remain unverified. |
| Only rules outside the selected path change | Restores |

At runtime `All()` selects all elements in the current repeat. Format 2 stores the matching method and policy ID of each repeat along the path. `All()` itself carries neither a key value nor a key type. Compare the complete definitions to detect a change of key type.

For format 1, scalar and `ByIndex` selections can be restored if they match the current definition. `ByKey` lacks the original policy ID and `All` lacks the original matching method. A saved selection containing either fails as a whole. Catch [`StructureSelectionRestoreException`](#report-invalid-requests-together) and let the user choose again against the current definition.

To check the complete schema, call `Compare` on definition snapshots exported with `ExportStructure(typeId)`. Inspect `Before.KeyPolicyId` and `After.KeyPolicyId`. Each change identifies a field with `SchemaId` and `FieldId`. Use `ParentSchemaId` and `ParentId` to trace its parent. Supply a `typeId` function that assigns the same type the same name across versions. Format 1 definitions are readable. Their policy IDs count as unspecified.

> Update `policyId` whenever you change how the key is computed or which keys are equal. The library cannot tell whether two functions are equivalent. Using only the `StructureSchemaKey` attribute leaves the policy ID unspecified.

<a id="distinguish-a-changed-type-from-a-missing-order-line"></a>

## Distinguish a changed type from a missing element

When reopening an order screen, check the saved definition first, then the selection, then the current order. See `CheckSavedFields` and `CheckRequestedRows` in the [executable examples](../tests/SelectionContracts/Program.cs).

| Change | What you can determine before reading input |
|---|---|
| Rename a property and retain the field ID, parent and type | The definitions agree and the selection restores. |
| Change quantity from `int` to `decimal` | Comparing definitions reveals the type change even if the quantity selection restores. |
| Change the quantity type and remove the amount | Comparing definitions shows both a modification and a removal. A selection including the amount fails to restore. |
| Move the shipping fee out of the delivery group to the order root | Even with `MemberId` still set to `fee`, the automatic ID changes and the old selection fails. See [moving a field with a stable ID](stable-ids.md). |

Only the input tells you which lines exist. Select prices for lines 10, 7 and 9 with three `ByKey` requests. If only line 7 exists, `Values` returns `Missing`, the price and `Missing` in that order. Both missing paths stop at the list of lines. To report “Line 10 is missing”, retain the requested keys in selection order and look up the original request by each result's `SelectionIndex`. [`All()` and filters](#map-results-back-to-screen-rows) can return several values per request, so a value's position in the result sequence is insufficient.

## Report invalid requests together

Pass requests to one `Select` call in screen order and save a single `SaveSelection()` result. Save the whole definition with `ExportStructure(typeId).ToJson()`. When reopening, inspect the definition changes and call `RestoreSelection` on the schema before selection. In the [order example](../tests/StructuralView.ViewKeys/Program.cs), set `current` to the positional schema `generated` and `json` to the keyed selection `saved`. Only the second request fails.

```csharp
var problems = new List<string>();
try
{
    current.RestoreSelection(json);
}
catch (StructureSelectionRestoreException error)
{
    foreach (var item in error.Errors)
    {
        var where = item.SelectionIndex is int i ? $"{i + 1} 番目" : "設定全体";
        problems.Add($"{where} {item.FieldId} {item.Message}");
    }
}
```

`StructureSelectionRestoreException` derives from `ArgumentException`. Any error prevents the entire selection from being restored. For each invalid request it could read, `Errors` lists the first error in saved order. `SelectionIndex` is zero-based. The code adds one for a user-facing position. The index is null for invalid JSON or a mismatch in the document's format, version or schema. `設定全体` denotes the entire setting. When available, `SchemaId` and `FieldId` identify the saved field. Use the index, IDs and definition changes to decide what to do. The text of `Message` is for explanation only.

In the [five-request test](../tests/SelectionContracts/Program.cs), `CheckSelectionFeedback` attempts to restore a retired price ID, a valid price, a duplicate of that request, a quantity with an obsolete parent ID and an out-of-range integer key. The reported positions are 1, 3, 4 and 5. Duplicates that depend on an input dictionary's comparer can only be detected when reading the input.

The [order screen example](../tests/SelectionContracts/SelectionScreen.cs) also retains each field's `SchemaId` and `Id` for auditing. To check line matching, it records the parent list's ID. Joining the failed requests with the definition changes lets the app report three issues before reading the order.

| Screen position | Request | Confirmed change |
|---|---|---|
| 1 | Unit price of line 7 | The matching policy ID for lines changed. |
| 3 | Shipping fee | The fee is absent from the previous parent. |
| 4 | Amount | The previous field ID is missing. |

The second request, line count, is valid. A definition diff alone may leave it unclear whether a field moved or disappeared. If the cause is uncertain, ask the user to review the saved request.

The [example of a field ID changing roles](../tests/SelectionContracts/SelectionScreen.cs) switches between adding a shipping fee once to one order definition and adding it to all orders. Even with the same declaration ID `quote/Cost`, the diff has both a removal and an addition for the same pair. The screen keeps both with `ToLookup(d => (d.SchemaId, d.FieldId))`. It reports a change of role for the fee and a missing field ID for the retired tax. To restore the selection, use the ID of the saved placement. To audit rules, record the declaration ID from the bulk addition.

You can restore the price of line 7 and the prices of all lines separately. Passing both to a single `Select` fails because they overlap.

## Map results back to screen rows

Shipment 1 has lines 7 and 8. In the [nested list example](../tests/SelectionContracts/SelectionScreen.cs), `CheckOrigins` gets six results from four requests.

| Request | Results |
|---|---|
| Price of line 10 in shipment 1 | Missing |
| Quantities of all lines in shipment 1 | 2, 3 |
| Price of line 9 in shipment 1 | Missing |
| Subtotals of all lines priced at 100 or more across shipments | 200, 450 |

One `Read` fetches the shipment list once. Use `Path` to trace shipment and line keys when present. Both missing paths stop at the lines of shipment 1. `All()` or `Where` can also yield zero values. Pairing each successive value with one request would misalign the screen.

Here `StructureValue.SelectionIndex` yields `0, 1, 1, 2, 3, 3`. Only a full read without a selection returns a null index. To retain empty result groups too, group a single read by request as in the [order example](../tests/StructuralView.ViewKeys/Program.cs).

Here `requests` is the array of four `StructureSelection<Shipment[]>` entries in table order. Use the `before` input from [`CheckOrigins`](../tests/SelectionContracts/SelectionScreen.cs) as `input`. Shipment 1 has lines 7 (100 × 2) and 8 (150 × 3). Shipment 2 is empty. `columns[1]` contains two quantities even though the first price is missing.

```csharp
var selected = schema.Select(requests);
var results = selected.Read(input).Values.ToLookup(v => v.SelectionIndex!.Value);
var columns = requests.Select((_, index) => results[index].ToArray()).ToArray();
```

Rebuild predicates in the app. When comparing, you may need values from both sides even when only one side matches the predicate. Both `Before.Values` and `After.Values` from the same `Compare` expose the request indices.

<a id="store-line-keys-and-field-ids-separately"></a>

## Store element keys and field IDs separately

A screen with a fixed list and a known integer key can store just the IDs, policy and key it needs. For user-defined nesting, [store all selectors](selection-parts.md) or [save the entire selection](restart.md).

In the [column settings example](../tests/SelectionContracts/StoredColumns.cs), the app knows the line type, the integer key and the types of quantity and price. At runtime it binds fields chosen in the UI. It compares the saved and current definitions and asks users to review changes. After checking field and parent IDs, it constructs selections with `ByKey` and `Get`. This avoids manually parsing selection JSON.

The example indexes the scalar values reached within one comparison by `Path`. Use a display row's `GetSourcePath()` or a value change's `Path` to find the original value, then `SelectionIndex` to find the column setting. The index cannot handle missing values, changes to parent nodes or links across comparisons. To persist nested selectors, see [storing selections in database columns](selection-parts.md#break-two-requests-into-four-element-selectors).

<a id="select-dictionary-keys-to-detect-added-and-removed-products"></a>

## Detect additions and removals by dictionary key

Use `AllKeys()` to compare product codes alone and `Key("A")` to check a particular code, as in [`SelectKeys`](../tests/StructuralView.ViewKeys/Program.cs). Neither operation reads product properties. `ByKey("A").Price` selects the product's price.

```csharp
    var schema = Inventory.StructureSchema;
    var items = Inventory.StructureFields.Items;
    var codes = schema.Select(items.AllKeys());
    var price = schema.Select(items.Key("A"), items.ByKey("A").Price);
    var before = new Inventory(new(StringComparer.OrdinalIgnoreCase)
        { ["A"] = new(10m), ["B"] = new(20m) });
    var after = new Inventory(new(StringComparer.OrdinalIgnoreCase)
        { ["a"] = new(15m), ["C"] = new(30m) });

    foreach (var change in codes.Compare(before, after).Changes)
        Console.WriteLine($"{change.Kind} {change.Path[^1].Key}"); // B を削除、C を追加 / Remove B, add C

    var saved = price.SaveSelection();
    foreach (var value in schema.RestoreSelection(saved).Read(after).Values)
        Console.WriteLine(value.Value); // a と 15 / a and 15
```

The example uses the following model.

```csharp
[GenerateStructureSchema("inventory")]
public sealed record Inventory(Dictionary<string, StockProduct> Items);
public sealed record StockProduct(decimal Price);
```

The dictionary's comparer treats `A` and `a` as the same key. Comparing the codes reports removal of B and addition of C. After restoration, `Key("A")` returns `a`, the spelling in the input, and `ByKey("A").Price` returns `15`. A nonexistent key returns `Missing`. For sets of scalars, `AllKeys()` and `Key(...)` have the same effect as `All()` and `ByKey(...)` respectively.

A dictionary key and its value share a logical position. If you select both, the tree holds the value there and `Values` returns both results in selection order. A true `StructureValue.IsMapKey` identifies a key result. In a field picker, look for `StructureFieldInfo.IsMapKey` directly under the dictionary definition.

## Select a rectangular array cell by coordinate

[Generated code](generated-shapes.md) and reflection expose a rectangular array's `Shape` and a repeat called `Cells`. Pass the actual subscript for each dimension to `ByCoordinate` in order. This also works with nonzero lower bounds. In [`ReadCell`](../tests/StructuralView.ViewKeys/Program.cs), the lower bounds are -2 and 4. Coordinate `(-2, 5)` selects the first position on the first axis and the second on the second axis.

```csharp
    var schema = StructureSchema.From<int[,]>("locations");
    var cells = schema.GetRepeat<int>("Cells");
    var quantity = cells.Element.GetField<int>();
    var saved = schema.Select(cells.ByCoordinate(-2, 5).Get(quantity)).SaveSelection();

    var input = (int[,])Array.CreateInstance(typeof(int), [2, 3], [-2, 4]);
    input[-2, 5] = 17;
    var value = schema.RestoreSelection(saved).Read(input).Values.Single();
    Console.WriteLine(value.Value); // 17
```

The library rejects a selector with the wrong number of subscripts at selection time. A coordinate outside the input's bounds yields `Missing`. You can read the cell's `Path[^1].Key` as an `IReadOnlyList<int>`. The [key and coordinate tests](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs) also save selections constructed at runtime from the definition in the same format.

## Use named tuples as dictionary values

For a product ID mapped to `(string Name, decimal Price)`, give the price an explicit name and getter with `b.Scalar("Price", x => x.Price)` as in the [handwritten example](../tests/StructuralView.ViewKeys/NamedPrices.cs). For generation, use a named record type for dictionary values to avoid registering both the source name and the underlying field `Item2`. The example selects the price of product 7 both ways and saves and restores the same selection. The key is an integer. Saving a tuple as a key is a separate concern.

## Compare individual flags or the entire set

The [shipping options example](../tests/StructuralView.GeneratorTests/ShapeContracts.cs) uses a signed `[Flags]` enum. [Generated code](generated-shapes.md) and reflection treat each set bit as an element, including unnamed bits. Keep tracking and frozen delivery enabled, and clear just the bit worth 4. The comparison reports one removal for 4. An empty set has no elements. Save `All()` for every bit or `ByKey(Delivery.Frozen)` for one. The [round-trip tests](../tests/StructuralView.ViewKeys/FlagSelections.cs) also save a composite dictionary key and a key of an ordinary enum. For settings shared with v0.3.0, see [compatibility](compatibility.md#upgrade-from-v030).

To count a change to the options as a single change, read the enum with a handwritten `Scalar`. Use the set representation for a screen that needs a list of individual bits added or removed.

To use the same matching rules with a different label, [set the display key](collection-display.md).
