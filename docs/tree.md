# Read values with reflection and display a custom tree

[日本語](tree.ja.md) · [All guides](README.md)

Show the subtotal and unit price of line 7 along with the shipping fee, using indentation to represent the hierarchy. For changes alone, see the [comparison table](../examples/OrderReview/order.md). Here you read the **tree after the change**, which includes the unchanged subtotal.

The [complete example](../examples/OrderTree/Program.cs) uses the [order model and sample data](../tests/OrderExample/Order.cs). It prints the Japanese tree below. Under `明細` (lines), the subtotal is 100.00 and the unit price is 50.00. Under `配送` (delivery), the shipping fee is 1,500.50.

```text
明細
  [Id=7]
    小計 = 100.00
    単価 = 50.00
配送
  送料 = 1,500.50
```

## Select by type and member name

When you cannot edit the model, use `StructureSchema.From<T>` to inspect public members and attributes. In the [order model](../tests/OrderExample/Order.cs), `[StructureSchemaKey]` on `Id` identifies each line. Reflection works without `[GenerateStructureSchema("orders")]` or `partial`. You can also [assign a key to a model without attributes](views.md#use-a-model-without-attributes).

```csharp
var schema = StructureSchema.From<Order>("orders");
var cost = schema.GetField<decimal>(nameof(Order.Shipping), nameof(ShippingOptions.Cost));
var lines = schema.GetRepeat<Line>(nameof(Order.Lines));
var line = lines.ByKey(7);
var selected = schema.Select(
    cost,
    line.Get(lines.Element.GetField<decimal>(nameof(Line.UnitPrice))),
    line.Get(lines.Element.GetField<decimal>(nameof(Line.Subtotal))));

var before = OrderCase.Before();
var after = OrderCase.After();
var comparison = selected.Compare(before, after);
StructureTree tree = comparison.After;
```

`GetField<decimal>` follows member IDs from parent to child and checks the value type before reading an order. Here the member IDs match the property names, so `nameof` works.

Reuse `comparison.After` for the revised order's `StructureTree`. If you only want to display one order, `selected.Read(after)` yields the same type of tree.

<a id="distinguish-a-line-key-from-a-field-id-and-a-label"></a>

## Distinguish element keys, field IDs and labels

The [stored order model](../examples/OrderReview/StoredOrder.cs) lets you select a unit price again even if the C# property name changes. In this example, retrieve the list definition with `var storedLines = StructureSchema.From<StoredOrder>("orders").GetRepeat<StoredLine>("Lines");`.

| Goal | Attribute on the model | Usage |
|---|---|---|
| Identify the order schema | `[GenerateStructureSchema("orders")]` | Supply the same ID to `StructureSchema.From<StoredOrder>("orders")` for reflection. |
| Track the same line after a reorder | `[StructureSchemaKey]` on `Id` | Select line 7 with `ByKey(7)`. |
| Identify the unit price within its parent | `[StructureSchemaMemberId("price")]` on `UnitPrice` | Use `storedLines.Element.GetField<decimal>("price")`. |
| Exclude internal cost from reads and comparisons | `[StructureSchemaIgnore]` on `InternalCost` | The schema excludes the field and skips its getter. |
| Choose a label for the screen | `[StructureDisplayName("単価")]` on `UnitPrice` | The same selection can be restored after the label changes. |

This unit price has `MemberId` equal to `price`. The field's `Id`, `auto:m:Lines/e/m:price`, includes the path to its parent. You specify the particular line when you select the field.

### Exclude a record's internal cost

When a positional record parameter generates a property, write `[property: StructureSchemaIgnore] decimal InternalCost` as in the [line model](../examples/OrderReview/StoredOrder.cs). Both source generation and reflection exclude the cost from reads and comparisons.

`[field: StructureSchemaIgnore]` targets the private backing field. The [analyzer in the package](../src/StructuralView.Generator/StructureAttributeTargetAnalyzer.cs) reports informational diagnostic `SVGEN004` by default. Even if the build succeeds, the public `InternalCost` property remains in both schemas and its value can still be read. For a public field you declared yourself, apply `[StructureSchemaIgnore]` directly to the field.

## Print each node

This small `RenderTree` walks the logical tree. Here `tree` is [the revised order](#select-by-type-and-member-name) and `ja` is `CultureInfo.GetCultureInfo("ja-JP")`. Use `selected.Read(after)` if you need only the current values. This example interprets integer keys as line IDs because it knows this model. Other paths can use positions or coordinates.

For a production UI, [use `ForDisplay`](display.md#build-a-custom-view) to apply labels, formats and visibility. To explain a blank value, inspect `value.Status` on `tree.Values` before inspecting `value.Value`.

| Status | What to tell the reader |
|---|---|
| `Missing` | The requested element is absent. |
| `NullAncestor` | A parent object is null. |
| `Present` with a null value | The field exists and currently holds null. |

Call `RenderTree(tree.Root, ja, ja)` with the root, the culture for labels and the culture for formatting values. Descend into each group and print each scalar in place. The path supplies the line ID.

```csharp
static string RenderTree(StructureNode root, CultureInfo uiCulture, CultureInfo culture)
{
    using var output = new StringWriter(culture) { NewLine = "\n" };
    WriteChildren(root, "");
    return output.ToString();

    void WriteChildren(StructureNode parent, string indent)
    {
        foreach (var node in parent.Children)
        {
            var label = node.Path[^1].Key is int id
                ? FormattableString.Invariant($"[Id={id}]")
                : node.GetDisplayName(uiCulture);
            output.Write(indent + label.ReplaceLineEndings(" "));
            if (node.Kind == StructureNodeKind.Group)
            {
                output.WriteLine();
                WriteChildren(node, indent + "  ");
                continue;
            }

            // Read only scalar values and format every amount with two decimal places.
            // 単一値だけを読み、金額はすべて小数点以下 2 桁でそろえる。
            var text = node.Value switch
            {
                null => "(null)",
                decimal amount => amount.ToString("N2", culture),
                var value => Convert.ToString(value, culture) ?? ""
            };
            output.WriteLine(" = " + text.ReplaceLineEndings(" "));
        }
    }
}
```

The function prints all amounts with two decimal places, including unit prices and subtotals. `GetDisplayName` translates the labels. The function controls value formatting, line breaks and indentation independently of the library's [Markdown and HTML renderers](display.md).

The [complete example](../examples/OrderTree/Program.cs) restores the same selection on a generated schema and checks that both trees render identically in Japanese and English. Install the [required SDK and runtimes](verification.md#standard-verification) and run the following command from the repository root.

```sh
dotnet run -c Release --project examples/OrderTree -f net10.0
```

> Reflection requires type information at runtime. For Native AOT, use a [generated schema](overview.md#choose-the-fields-to-compare) or register the getters yourself.

<a id="find-a-unit-price-starting-at-a-line"></a>

## Find a value starting at one element

The [selection example](#select-by-type-and-member-name) assigns the revised snapshot, `comparison.After`, to `tree`. Look up line 7 by key and read the unit price of 50 relative to that node.

```csharp
var linePath = StructurePath.Root.AppendMember(nameof(Order.Lines)).AppendKey(7);
var pricePath = linePath.AppendMember(nameof(Line.UnitPrice));
if (tree.TryGetNode(linePath, out var row))
{
    var relative = pricePath.RelativeTo(row.Path);
    if (!row.TryGetNode(relative, out var price) || price.Value is not 50m)
        throw new InvalidOperationException("明細 7 の単価を確認してください。");

    var values = row.EnumerateScalars().ToArray();
    if (values.All(item => item.Path.LastSegment?.MemberId != nameof(Line.UnitPrice)))
        throw new InvalidOperationException("単価が明細に含まれていません。");
}
else throw new InvalidOperationException("明細 7 がありません。");
```

`row.EnumerateNodes()` starts with the line itself and walks its children depth first in order. `EnumerateScalars()` returns only the scalar nodes, here the selected price and subtotal. The `Path` of each node you look up or enumerate is always relative to the root of the original tree.

| Goal | Operation |
|---|---|
| Address the third element of a positional list | Call `AppendIndex(2)` on the list path. Use the original index before selection. |
| Convert a price path relative to a line into an order path | `linePath.Concat(relative)` |
| Reuse path segments | Build from the root with `StructurePath.Create(segments)`. Add one segment with `Append(segment)`. |
| Walk up the path starting at the leaf | `pricePath.LeafFirst()` |

With `AppendKey`, match the list's declared key type, comparer and policy ID. For example, `AppendKey("A", StringComparer.OrdinalIgnoreCase, "code")` can find `"a"` in a list with the same rules. Reusing an existing path preserves its matching rules. Use `Equals` to check whether two positions are the same. `RelativeTo` throws `ArgumentException` if the specified base is outside the path's ancestry.

## Inspect empty lists and reasons for changes

Even if the line list contains no elements, its node has `GroupKind` equal to `KeyedSequence` and `KeyType` equal to `typeof(int)`. If the list itself is null, the node is a scalar and both properties are null.

- For an ordered list, `change.BeforeIndex` on removal and `change.AfterIndex` on addition give zero-based positions in their respective inputs. Filtering by key preserves the original indices. Both indices are null for unordered dictionaries and sets.
- When dictionary key equality changes, the entire dictionary is `Modified`. Its `change.PolicyChanges` includes `StructureCollectionPolicyChange.KeyEquality`. Other flags distinguish changes in group kind, value comparison and ordering rules. A simple price change or a reorder under unchanged rules yields `None`.

The [navigation and comparison tests](../tests/ChangeReuse/TreeNavigation.cs) cover matching differently spelled keys, preserving original positions after selection and changing multiple policies together.

To show two revisions side by side, [find each display node's counterpart](display.md#build-a-custom-view).
