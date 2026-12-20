# Choose which fields to compare

[日本語](selection.ja.md) · [All guides](README.md)

By default, the [generated schema](quick-start.md) reads and compares all its fields. Call `Select` when a particular task needs only a subset.

Suppose you need to check the shipping fee and just two values on line 7, its unit price and subtotal. Start with the field definitions and follow the selection through to the values in an order.

The snippets come from the [complete order review example](../examples/OrderReview/Program.cs). The [model and sample data](../tests/OrderExample/Order.cs) provide `OrderCase.Before()` and `OrderCase.After()` for `before` and `after`. With the [required SDK and runtimes](verification.md#standard-verification) installed, run this command from the repository root to see the changes to the unit price and shipping fee.

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0
```

<a id="select-fields-from-the-order-tree"></a>

## Choose fields from the schema tree

The [order model](../tests/OrderExample/Order.cs) contains shipping options and a list of lines. You can inspect the entire structure before reading any orders.

```text
Order
├─ Shipping
│  └─ Cost
└─ Lines  (repeated, matched by Id)
   └─ Line  (group)
      ├─ Id
      ├─ UnitPrice
      ├─ Quantity
      └─ Subtotal  (UnitPrice × Quantity)
```

`Order.StructureSchema` defines how to read and compare this tree. `Order.StructureFields` gives you typed access to fields by name. For example, `Order.StructureFields.Lines.UnitPrice` describes the unit price common to all lines. Use this definition in a [condition](display.md#filter-lines-by-display-text). To read a specific price, supply the line as well, as in `Order.StructureFields.Lines.ByKey(7).UnitPrice`.

```csharp
var schema = Order.StructureSchema;
var fields = Order.StructureFields;
// Follow line 7 by ID even if it moves to a different position.
// 明細が移動しても ID 7 の単価と小計を追跡する。
var line = fields.Lines.ByKey(7);
var selected = schema.Select(fields.Shipping.Cost, line.UnitPrice, line.Subtotal);
```

`Select` checks that each field and its element selectors fit together and returns a `StructureSchema<Order>` for that selection. It reads no order data at this point. When evaluating an order, the schema checks the keys it needs to match the lines. It leaves the unit price of line 8 untouched.

| Scope | Selector | What happens when lines move |
|---|---|---|
| Line 7 | `ByKey(7)` | Follows the line with the same key. |
| Every line | `All()` | Uses the list's matching rules. |
| First element | `ByIndex(0)` | Takes the first element of a positional list. The keyed list in this example does not support this selector. |
| Matching lines | [Filter on raw values or formatted text](display.md#filter-lines-by-display-text) | A comparison includes both sides when either side matches. |

> If a line has a field with the same name as a list operation, such as `Source` or `Where`, select the element first, as in `lines.ByKey(7).Source`. To get the definition of a string field called `Source` for a predicate, use `lines.Source.Element.GetField<string>("Source")`.

<a id="filter-by-product-code"></a>

## Filter by a nested field

In the [example with two lists of the same type](filters.md), `lines.Where(lines.Product.Code, code => code == "A").Price` selects prices for product A on the current list. Passing a field from the previous list by mistake causes a compile error. To reuse a shared field definition intentionally, access the target list's `Source`.

## Let users choose fields at runtime

To let a user pick a column before any data arrives, build a menu from the **full** schema. This standalone `Program.cs` uses a [new console app](quick-start.md) with one list. It simulates choosing Price for item 7 and saving a tuple in memory. The two inputs arrive after the choice.

```csharp
using Immutive.StructuralView;
using System.Globalization;

var schema = Catalog.StructureSchema;
var items = schema.GetFields().Single();
var element = schema.GetFields(items).Single();
var menu = schema.GetFields(element).Where(f => f.Kind == StructureFieldKind.Scalar).ToArray();
foreach (var field in menu)
    Console.WriteLine(field.GetDisplayName(CultureInfo.GetCultureInfo("ja-JP")));

var choice = menu.Single(f => f.MemberId == "price");
var saved = (choice.SchemaId, choice.Id, Key: 7);

if (!schema.TryGetField(saved.SchemaId, saved.Id, out var column))
    throw new InvalidOperationException("Choose a column again.");
var request = schema.GetSelection(column, StructureElementSelector.ByKey(items, saved.Key));
var selected = schema.Select(request);
var before = new Catalog([new(7, 50), new(8, 60)]);
var after = new Catalog([new(8, 60), new(7, 75)]);
var diff = selected.Compare(before, after);
foreach (var value in diff.After.Values)
    Console.WriteLine($"{value.SelectionIndex} -> {value.Value}");
Console.WriteLine(diff.Changes.Count());

[GenerateStructureSchema("catalog")]
public record Catalog(Item[] Items);
public record Item(
    [property: StructureSchemaKey] int Id,
    [property: StructureSchemaMemberId("price"), StructureDisplayName("単価")] int Price);
```

```text
Id
単価
0 -> 75
1
```

`Price` is the C# name and `price` the member ID. `単価` is the fixed Japanese label shown here. Save the definition's `(SchemaId, Id)` and the element key `7`. The first request (`SelectionIndex` 0) finds 75 after the reorder. There is one change, from 50 to 75. `Path` locates a value in this input. Display text can change with the language.

**Development build.** Keep the two IDs together in a `StructureFieldReference`. In the example, use `var saved = (choice.Reference, Key: 7);` and look up the column with `schema.TryGetField(saved.Reference, out var column)`. The reference identifies a column. Keep the row key separately, or use `SaveSelection()` for the entire selection.

Try `"Id"` in place of `"price"`. The same item still has ID 7, so the change count becomes zero. Use `selected.Read(after)` for a single snapshot. For [persistent settings](selection-parts.md), keep the list's identity and matching rule too. Check the saved definition before restoring user choices.

**Applying this to the order example.** Return to [the original order schema](#choose-fields-from-the-schema-tree) for the rest of this guide.

Populate the picker with `schema.GetFields()` and `schema.GetFields(parent)`. Save `StructureFieldInfo.SchemaId` and `Id` together. A field added later can have its own schema ID. If `schema.TryGetField(schemaId, fieldId, out var field)` returns `false`, ask the user to choose again from the current definition.

Keep the complete schema you had before calling `Select` so that the user can change the selection later. Calling `GetSelection` on a schema whose `IsSelected` is `true` throws `InvalidOperationException`.

The development build warns about direct calls such as `schema.Select(field).Select(other)` (`SVGEN006`). Use `schema.Select(field, other)` to select both. Call `Read` or `Compare` on the selection. Start from the full schema for `Extend`, `BeginEdit` or `Validate`. The analyzer checks direct calls only. Runtime checks also apply to selections passed through variables.

`GetSelection` takes a field whose `Kind` is `Scalar`. In the [example that retrieves a price by its saved IDs](../tests/SelectionContracts/StoredColumns.cs), consider the repeated field `lines` and its price field `price`. To select the unit price of line 7, use `schema.GetSelection(price, StructureElementSelector.ByKey(lines, 7))`. Pass the result to `schema.Select(...)` alongside typed selections. Supply a key of type `lines.KeyType`. For integer keys, the application must parse any string input.

`schema.GetAncestors(field)` enumerates ancestors from the immediate parent up to the top-level field. Reverse that order and supply one selector for each ancestor of kind `Repeated`, from outermost to innermost. In `CheckLogicalTree` in the [shipment example](../tests/SelectionContracts/Program.cs), specify shipment ID 7 first, then quantity index 1. The shipping fee has no repeated ancestors, so `schema.GetSelection(cost)` is sufficient.

| Scope | `StructureElementSelector` method |
|---|---|
| Every line | `All(lines)` |
| Matching lines | `Where<decimal>(lines, price, value => value >= 100m)` or `WhereDisplayValue(lines, price, style, test)` |
| First element of a positional list | `ByIndex(items, 0)` |
| One element of a multidimensional array | `ByCoordinate(cells, 2, 4)` |

To retrieve the dictionary key or array coordinate itself, use the immediate child of the repeated field with `IsMapKey` set to `true`. To retrieve the value of a specific cell, choose the value field and use `ByCoordinate` to identify its position. See the [cell selection tests](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs).

For selections built with `GetSelection`, `Select` validates the path and selector order before reading any input. A key or predicate type mismatch can raise `ArgumentException` while you construct the selector. Selections that include `Where` or `WhereDisplayValue` contain functions and cannot be saved.

## Read the results

| What do you need? | Call |
|---|---|
| Current values or a tree to reuse | `Read(input)` |
| A yes or no answer | `Compare(before, after).HasChanges` |
| A running total in one pass | `VisitValues` for values or `VisitChanges` for differences |
| Details now or later | Keep one `Compare` result and read `Changes`, `Before` and `After` |
| Two trees already read by the same schema instance | `CompareTrees` |

With the same immutable reference on both sides, the comparison can skip getters entirely. A clean result does not validate the getters. See [evaluation and reuse](design.md).

In the [field selection example](#choose-fields-from-the-schema-tree), `selected` includes the shipping fee for the order and two fields on line 7, its unit price and subtotal. `after` is the revised order. Its unit price for line 7 is 50.

Use `Read` for one order and `Compare` for two. Both provide access to values through the same type of tree.

```csharp
StructureTree tree = selected.Read(after);
```

| Goal | Call | Result in this example |
|---|---|---|
| Read one order | `tree.Values` | 1500.5, 50 and 100 in selection order |
| Explore the selected tree | `tree.Root` | Selected values under shipping and lines |
| Review changes | `var comparison = selected.Compare(before, after);` | Two changes in `comparison.Changes`, to the unit price and shipping fee |
| Show the revised order from a comparison | `comparison.After.Values` | Reuses values the comparison has read |

Each call to `Read` or `Compare` starts a new evaluation. From one result, you can repeatedly access the list of values, explore the tree and [display it in multiple languages](display.md).

A missing line key yields `Missing`. A null parent on the path yields `NullAncestor`. Reaching a field whose value is null yields `Present` with a null value. `All()` on an empty list yields zero values.

<a id="avoid-reading-the-same-price-twice"></a>

## Avoid reading the same value twice

Once you have both orders, create `var comparison = selected.Compare(before, after);` and share that result across views. The [getter count example](../tests/ChangeReuse/TreeReuse.cs) opens an order with a single line. The following counts are cumulative for a comparison without a predicate.

| Action | Reads of the old price | Reads of the new price |
|---|---:|---:|
| Set up the comparison | 0 | 0 |
| Enumerate `comparison.Before.Values` | 1 | 0 |
| Enumerate `comparison.Changes` | 1 | 1 |
| Enumerate `comparison.After.Values` | 1 | 1 |

<a id="compare-an-order-you-already-read"></a>

## Compare with a previous read

If a revision arrives after you display the original order, keep the first `Read` result. The [order example](../examples/OrderReview/Program.cs) selects lines priced at 100 or more. The unit price on line 7 drops from 100 to 50. Here `lines` is `fields.Lines`.

```csharp
var byValue = lines.Where(lines.UnitPrice, amount => amount >= 100m);
var prices = schema.Select(byValue.UnitPrice);
var original = prices.Read(before);
var path = original.Values.Single().Path;

var revised = prices.Read(after);
var result = prices.CompareTrees(original, revised);
bool found = result.After.TryGetNode(path, out var unitPrice);
```

| Operation at the same path | Result |
|---|---|
| `original.TryGetNode(path, out var oldPrice)` | `true`. The original price is 100. |
| `revised.TryGetNode(path, out _)` | `false`. The revised line alone fails the predicate. |
| `result.After.TryGetNode(path, out var unitPrice)` | `true`. The old price qualifies, so the comparison includes the new price of 50. |
| `result.Changes.Single().Kind` | `Modified`. The line still exists. |

Both trees must come from **`Read` on the same instance of `prices`**. Passing results from a new `Select` or `RestoreSelection`, or the `Before` or `After` side of a comparison, raises `ArgumentException`. You can reuse `original` with another revision. The schema reads remaining values on demand. Keep the input immutable for as long as you use the results.

When [comparing an immutable input with itself](../tests/ChangeReuse/SnapshotSharing.cs), both `prices.Compare(before, before)` and `prices.CompareTrees(original, original)` can skip getters and predicates when you only ask for changes. To check for getter errors too, enumerate `Values` and read the target values. Two separate `Read` calls on the same `before` retain their own evaluations.

### When input types or units differ

In the [example comparing imported data to a quote](../tests/ChangeReuse/CommonOrder.cs), the application converts 1,250 cents to 12.50 in the same currency and matches product codes without regard to case. Convert both inputs to a common line type, then call `Read` on the same schema. The application chooses the conversion and matching rules.

| Import | Quote | Result |
|---|---|---|
| A, 1,250 cents | a, 12.50 | Match |
| B, 400 cents | b, 4.75 | Unit price changed from 4.00 to 4.75 |
| C, 600 cents | d, 6.00 | C removed and d added, each at original index 2 |

## Trace a change or display node back to a field

For results from `Select` or `RestoreSelection`, call `schema.TryGetField(change, out var field)` to retrieve the field definition for a change. A reorder points to the repeated field. For a `StructureDisplayNode` from `ForDisplay`, use `schema.TryGetField(row, out var field)`. In the [example with identical column labels](../tests/SelectionContracts/StoredColumns.cs), unit price and quantity remain distinguishable by their definitions.

Use the schema that supplied the selection. Lookup returns `false` for a result from a different definition, a comparison without a selection, the display root or a synthetic heading. To find the line as well, inspect the key in the change's `Path` or the display node's `GetSourcePath()`.

## Look up a value by path

If you already know the line ID, use `ByKey` to select it. From a displayed item, pass the logical path returned by `GetSourcePath()` to `TryGetNode`. `StructurePath.Root` points to the root. Lookup evaluates any keys or predicates it needs along the way.

An existing node returns `true` even if its value is null. A position outside the selection or absent from the tree returns `false`. The `Path` of a `Missing` value can point to the last parent reached. Check `Status` to see whether the requested value was found, and use the [original selection index](keys.md#map-results-back-to-screen-rows) to distinguish missing results that share a path. Matching paths across definitions do not guarantee that the getters have the same meaning.

If a getter throws, accessing that field again on the same result reproduces the failure. After correcting the input, start a new evaluation.

## Process changes in a single pass

Use the [selected fields and two snapshots](#choose-fields-from-the-schema-tree) from the order example. The unit price and shipping change, while the subtotal stays at 100. The visitor receives two changes.

If you only need to know whether anything changed, `comparison.HasChanges` stops at the first change. To count many changes, handle them as they arrive.

```csharp
var counter = new ChangeCounter();
selected.VisitChanges(before, after, ref counter);
```

```csharp
internal struct ChangeCounter : IStructureChangeVisitor
{
    public int Count { get; private set; }

    public bool Modified<TValue>(in StructureVisitPath path, TValue before, TValue after)
    {
        Count++;
        return true;
    }

    public bool Structural(StructureChange change)
    {
        Count++;
        return true;
    }
}
```

`Modified` receives value changes. `Structural` receives changes such as additions, removals and reorders. Return `true` to continue or `false` to stop. Here `counter.Count` is 2.

[Complete order example](../examples/OrderReview/Program.cs) · [Counting changes and reusing details with 512 lines](../benchmarks/README.md)
