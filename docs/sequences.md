# Compare values at a specific array index

[日本語](sequences.ja.md) · [All guides](README.md)

A cart has an array of discounts and a list of product lines. The lines can move, so we identify each one by ID. Each discount and fee has a fixed meaning within its array, so we select it by index.

In the value tree, each amount is a direct child of `Discounts`. Each child of `Lines` is a line with its own `Fees`. `ByIndex(1)` selects the second element of the original array.

Use this complete `Program.cs` in [a console app with the package installed](package-usage.md). Keep the arrays unchanged for as long as you use the results.

```csharp
using System;
using System.Linq;
using Immutive.StructuralView;

var before = new Cart([10, 20], [new(7, [2, 3]), new(8, [5, 6])]);
var after = new Cart([11, 15, 5], [new(8, [9, 7]), new(7, [1, 4])]);
var fields = Cart.StructureFields;
// Follow the line by ID across reordering, then select its fee by position.
// 明細は移動しても ID で追い、その明細内の手数料は位置で選びます。
var selected = Cart.StructureSchema.Select(
    fields.Discounts.ByIndex(1),
    fields.Lines.ByKey(7).Fees.ByIndex(1));
var comparison = selected.Compare(before, after);
Console.WriteLine(string.Join(", ", comparison.Before.Values.Select(v => v.Value)));
Console.WriteLine(string.Join(", ", comparison.After.Values.Select(v => v.Value)));
Console.WriteLine(comparison.Changes.Count());

// Read all discounts with a separate, handwritten schema.
// 手書きの定義では、割引額だけをすべて読みます。
var discounts = StructureSchema.Define<Cart>("discounts",
    b => b.RepeatValues<int[], int>("Discounts", cart => cart.Discounts));
Console.WriteLine(discounts.Read(after).Values.Count());

[GenerateStructureSchema("cart")]
internal sealed record Cart(int[] Discounts, CartLine[] Lines);
internal sealed record CartLine([property: StructureSchemaKey] int Id, int[] Fees);
```

The first two lines show the selected values before and after the revision. The next two show the number of changes and the total number of discounts in the revised cart.

```text
20, 3
15, 4
2
3
```

| Selected amount | Before | After |
|---|---:|---:|
| Second discount | 20 | 15 |
| Second fee on line 7 | 3 | 4 |

There are two changes. To include the new discount of 5 at the end of the array, select `fields.Discounts.All()`. See the [runnable checks and expected values](../tests/StructuralView.AotSmoke/SequenceExample.cs).

## Conditions and missing values

- `fields.Discounts.Where(amount => amount > 17)` selects positions that satisfy the condition on either side of the comparison. Here it compares 20 with 15. Use `WhereDisplayValue(style, test)` to [search translated or formatted text](display.md#filter-lines-by-display-text).
- When `Read` cannot find the element at the specified position, its status is `Missing`. A null array produces `NullAncestor`. A null element in `int?[]` has status `Present`.
- You can save and restore selections made with `All()` and `ByIndex`. [Rebuild selections that use predicates at runtime](filters.md).

<a id="define-only-the-discounts-at-runtime"></a>

## Define an array field at runtime

Pass the declared collection type and element type to `RepeatValues` in that order. It accepts one-dimensional arrays and sequences implementing `IReadOnlyCollection<T>`.

The handwritten schema above has ID `discounts`, so it cannot restore selections saved under `cart`. To reuse a selection, match the schema ID, member IDs and matching rules as in the next example.

### Read an array and a read-only list with the same selection

The [discounts and fees example](../examples/OrderReview/Adjustments.cs) stores discounts in a `decimal[]` and fees in an `IReadOnlyList<decimal?>`. It selects the second discount and first fee. It saves that selection with a generated schema, then restores it with handwritten and reflection-based schemas that use the same IDs.

Run this separate `Program.cs`. Both definitions use `rates`, `discount` and `Fees`. One saved selection reads the second discount and first fee in that order.

```csharp
using Immutive.StructuralView;

var generated = Rates.StructureSchema;
var settings = generated.Select(Rates.StructureFields.Discounts.ByIndex(1),
    Rates.StructureFields.Fees.ByIndex(0)).SaveSelection();
var manual = StructureSchema.Define<Rates>("rates", b =>
{
    b.RepeatValues<int[], int>("discount", x => x.Discounts);
    b.RepeatValues<IReadOnlyList<decimal?>, decimal?>("Fees", x => x.Fees);
});
var restored = manual.RestoreSelection(settings);
foreach (var value in restored.Read(new Rates([10, 20], [7m])).Values)
    Console.WriteLine(value.Value);

[GenerateStructureSchema("rates")]
public record Rates(
    [property: StructureSchemaMemberId("discount")] int[] Discounts,
    IReadOnlyList<decimal?> Fees);
```

```text
20
7
```

Swap the discounts to `[20, 10]`. The same index now returns 10. To follow an item when it moves, [match by a stable key](keys.md).

| First fee | Status | Value |
|---|---|---|
| Amount pending | `Present` | `null` |
| Amount confirmed | `Present` | `7` |
| Empty fee list | `Missing` | No value |

### Select a position in a collection without an indexer

Suppose `IReadOnlyCollection<int> Costs` contains a `Queue<int>` with 2 followed by 3. Then `Costs.ByIndex(1)` selects 3. Positions start at zero and follow enumeration order. Use collections with a stable enumeration order for positional comparison. Enumerating a collection may also read other elements.

| Elements | Generated selection | Handwritten definition |
|---|---|---|
| Scalars such as amounts | `fields.Costs.ByIndex(1)` | `RepeatValues` |
| Products identified by ID | `fields.Products.ByKey(7).Price` | `Repeat` with a key selector |
| Child parts of the same type | `fields.Children.ByIndex(0).Id` | `RepeatSelf` to reuse the parent's definition |

In a recursive list, elements with `[StructureSchemaKey]` are matched by key within each parent. For dictionaries and sets, use a declared type that [expresses how elements match](keys.md), such as `IReadOnlyDictionary<TKey, TValue>` or `IReadOnlySet<T>`. Positional matching is rejected when you pass a set as `IReadOnlyCollection<T>`.

The [generator tests for read-only collections and child parts](../tests/StructuralView.GeneratorTests/Program.cs) restore a saved selection with a reflection-based schema and check that the values agree.

[Choose a schema construction method](views.md) · [Select and read values](selection.md)
