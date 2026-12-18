# Display and search a comparison

[日本語](display.ja.md) · [All guides](README.md)

To keep a full history, compare the fields first and hide some changes on screen. If you can skip reading a value altogether, exclude it before comparing.

<a id="exclude-shipping-from-the-comparison-or-hide-it-in-the-display"></a>

## Exclude a field from comparison or hide it on screen?

Suppose a reviewer approves unit price discounts while another team sets shipping. The reviewer needs only the price, but an auditor needs both changes from the same order revision. The [sample order](overview.md#choose-the-fields-to-compare) has two changes. Line 7 costs less and shipping costs more. Compare two ways to show just the price on screen.

| Goal | Operation | Changes | Shipping fee |
|---|---|---|---|
| Check price changes only | `Select` | 1 | Never read |
| Keep both changes for audit and show only the price for review | `ForDisplay` | 2 | Read once per side |

[Compare both results in the Playground](https://immutive.github.io/StructuralView/playground/?case=49&value=50)

**Check permissions before sharing.** Hiding shipping changes the presentation. The comparison can still contain the fee and the original paths can expose real keys. Authorize the data in your app, then inspect what you send, including labels and keys.

Use `schema.Select(line.UnitPrice)` to avoid reading shipping. To keep the change, compare both fields. Then hide the shipping group with `WithMember` or the fee alone with `HiddenPaths`. Hidden amounts remain accessible in the source tree.

[Layouts](rendering.md) · [Label and format overrides](display-defaults.md)

<details>
<summary>Run the full example and write Markdown and HTML</summary>

Run the [order example](../examples/OrderReview/Program.cs) from the repository root. The following snippets use the same inputs.

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0 -- artifacts/example
```

</details>

## Build a custom view

Start with [the three selected fields](selection.md#choose-fields-from-the-schema-tree). In [Program.cs](../examples/OrderReview/Program.cs), `tree = selected.Read(after)` is the current order, `comparison = selected.Compare(before, after)` compares two snapshots, and `japanese` sets both cultures to `ja-JP` and the path separator to `・`.

| Selected field | Before → after | After hiding shipping |
|---|---|---|
| Shipping | 1200 → 1500.5 | Hidden change |
| Line 7, unit price | 100 → 50 | Visible change |
| Line 7, subtotal | 100 → 100 | Unchanged, omitted by the default comparison view |

Only one changed value remains visible on the right. That is why `Single()` works here. For other inputs, iterate with `foreach (var value in screen.After.Values)` to handle zero or many.

The customer sees the new unit price. Use `GetCounterpart` to find the previous price.

```csharp
StructureDisplayTree current = tree.ForDisplay(japanese);
var customer = japanese.WithMember<Order>(nameof(Order.Shipping), new() { Hidden = true });
var screen = comparison.ForDisplay(customer);
var price = screen.After.Values.Single();
var previous = screen.GetCounterpart(price);
Console.WriteLine($"{price.DisplayPath}  {previous?.Text} → {price.Text}  {price.Status}");
```

```text
明細・7・単価  100 → 50  変更
```

This reads “Lines · 7 · Unit price, 100 → 50, Modified.”

- **Navigate the hierarchy.** Start with `current.Root`, follow `Children` and display `Name` and `Text`. Hiding the root makes `Root` null. Hiding all its children leaves the root in place. Display strings are plain text. Escape them if you insert them into HTML yourself.
- **List the values.** `current.Values` yields scalar nodes in display order. Use `IsEmptyString` and `IsNull` to distinguish empty strings from nulls. To send an unrounded decimal price to another system, take the original value from `tree.Values`.
- **Match the two sides.** Both `screen.Before` and `screen.After` are `StructureDisplayTree` values. `GetCounterpart` follows the comparison's matches even after reordering. It returns `null` if the other side has no visible match. For additions and removals, you can walk the children on the side where the item exists.
- **Count changes.** Here `ChangeCount` is 2 and `HiddenChangeCount` is 1. Hiding part of a new line counts the addition once in `PartiallyVisibleChangeCount`. If flattening removes the node for a change but the entire change is still visible, `UnrepresentedChangeCount` includes it.

For example, swap lines 7 and 8 and hide line 8. Only line 7 is visible on each side. The reorder contributes one to `HiddenChangeCount`, even though the list node still reports the original `StructureChangeKind.Reordered` change.

`ForDisplay` formats the visible items together. Reuse the result when redrawing the same view. A comparison shows items related to changes by default. Set `DifferencesOnly = false` to include unchanged items too. `Layout` affects the output table and leaves the tree structure intact.

### Inspect individual changes

The [custom view](#build-a-custom-view) creates `screen` from `comparison` and hides shipping. Both the unit price and shipping changed, so `screen.Changes` still contains two changes. The loop below skips hidden changes and prints just the unit price change. [Check the counts in example 49](https://immutive.github.io/StructuralView/playground/?case=49&value=50)
`screen.Changes` includes hidden changes in the order of the original comparison. Each entry's `Change` is the corresponding change from `comparison.Changes`. `Before` and `After` give the display nodes representing the change directly. For additions, `Before` is null. For removals, `After` is null. Hiding or flattening a node can also leave either reference null.

```csharp
foreach (var item in screen.Changes)
{
    if (item.Visibility == StructureChangeVisibility.Hidden) continue;
    var node = item.After ?? item.Before;
    Console.WriteLine($"{item.Change.Kind}  {node?.DisplayPath}  {item.Visibility}");
}
```

- `Visibility` is `Visible` if the entire change can be seen, `PartiallyVisible` if only part is visible and `Hidden` otherwise. Check this separately from whether the node exists. A list can remain visible when its reorder is hidden.
- From a display node, follow `DirectChange` back to the change at that location. The unit price on a newly added line is part of the addition. Its `DirectChange` is null and its `RelatedChange` points to that addition. When a null shipping group receives a value, the group has `IsBoundary` set to `true`. The single change at that boundary includes its child fee.
- For a modified scalar whose old and new values format to the same text, `HasDisplayCollision` is `true`. Use this flag to detect rounding collisions without parsing translated status messages.

### Change the order or hierarchy on one side

Use the [comparison and Japanese style](overview.md#display-one-comparison-in-two-languages) from the order example. `comparison` contains the two snapshots, and `japanese` sets the starting appearance for both sides.

To move only the revised shipping fee up one level, pass the original style first and the revised style second. Each side can have its own labels, language, formats and hidden items. Both styles must agree on `DifferencesOnly` because the comparison uses a single setting for that filter.

```csharp
var compact = japanese.WithMember<Order>(nameof(Order.Shipping),
    new() { Flatten = true, FlattenSeparator = "・" });
var review = comparison.ForDisplay(japanese, compact);
foreach (var (leftNode, rightNode) in review.EnumeratePairs(StructureComparisonOrder.Before))
    Console.WriteLine($"{leftNode?.Depth} {leftNode?.Name} → {rightNode?.Depth} {rightNode?.Name}");
```

- `EnumeratePairs()` preserves the after side's display order by default. The example prefers the before side. An item unique to the other side goes immediately before the next match on that side or at the end if no match follows. The same fee is at depth 2 before and depth 1 after.
- Call `EnumerateNodes()` on a display tree or any display node to walk it in depth-first order, starting with the node itself. `Depth` starts at 0 for the display root. `SourceIndex` gives the original list position, and `DisplayIndex` gives the position within the displayed parent. Both are zero-based. If you hide the first line, the line at original index 1 moves to display index 0.
- `node.GetSourceNode()` returns the underlying node. Given a visible node on the after side, `review.GetSourceNode(node, StructureSide.Before)` retrieves the corresponding original value even when that item is hidden on the before side. A side that never had a value, such as the before side of an addition, returns `null`. Use `review.GetSourceIndex(node, StructureSide.Before)` for its original list index. `GetCounterpart` and `GetSourceNode` on a display comparison also return `null` when passed a node from a separate call to `ForDisplay`.

The [display and matching tests](../tests/DisplayContracts/DisplayChanges.cs) cover hiding on one side, flattening and combinations of additions, removals and reordering.

> Display trees keep references to the original values and changes. `GetSourcePath()` includes actual keys. Hiding items cannot enforce access control. Check which data and keys you share before passing the view to someone else.

## Language and number formats

Use .NET's `Display` attribute for names and `DisplayFormat` for the shipping amount. See the [model](../tests/OrderExample/Order.cs) and the [Japanese](../tests/OrderExample/Labels.ja.resx) and [default](../tests/OrderExample/Labels.resx) resources.

- `UICulture` selects the language for headings, field names and enum values. `Culture` formats dates and numbers. They default to `CurrentUICulture` and `CurrentCulture` when the style is created.
- `GetFields()` returns the top-level fields. `GetFields(parent)` returns the direct children. You can call a field's `GetDisplayName(ja)` before any order is available.
- `DisplayFormat.DataFormatString` formats a value and `NullDisplayText` supplies text for null. A missing line has a separate state. Scalar formats cannot be applied to a whole group.

<a id="customize-the-names-and-order-on-a-shipping-slip"></a>

### Change labels and field order for one report

In the [shipping slip model](../examples/OrderReview/ShippingNotice.cs), the slip number appears first and the fee follows. Generated and reflection-based schemas use the same attributes.

| Setting | Example | .NET attributes you can keep |
|---|---|---|
| Fixed name | `[StructureDisplayName("送料")]` | `Display.Order` and `DisplayFormat` |
| Name by language | `[StructureDisplayName(typeof(ShippingNotice), nameof(ShippingNotice.FeeName))]` | `Display.Order` and `DisplayFormat` |
| Display order | `[StructureDisplayOrder(1)]` | `Display.Name` and `DisplayFormat` |

`public static string FeeName(CultureInfo ui)` receives the `UICulture`. The slip number keeps the label “No.” from `Display`. The fee displays as “送料” in Japanese and “Shipping fee” in English. Lower order numbers come first. This preserves the comparison order and persisted field IDs.

## Choose a layout

In [eight views of one order](../examples/OrderReview/tables.md), the unit price on line 7 halves and the quantity doubles. The wide table makes the unchanged subtotal easy to see. The long table can show only the changed fields. The [layout example](../examples/OrderReview/OrderLayouts.cs) compares the orders once at the start.

| What you want to see | Layout | Output |
|---|---|---|
| Hierarchy of the order | `Tree` | Nested list for a single input, hierarchical table for a comparison |
| Field locations and values | `Flat()` | One row per item with its full display path and value |
| Shipping and lines separately | `Grouped()` | Tables with group headings |
| Unit price, quantity and subtotal | `Flat(StructureTableShape.Wide)` | One row per line and one column per field |
| Only the fields that changed | `Flat(StructureTableShape.Long)` | One row per line and field combination |

`japanese` is the [style in the order walkthrough](overview.md#display-one-comparison-in-two-languages). With no layout specified, a single input uses a hierarchical display and a comparison uses a table of paths and values. Both `Flat` and `Grouped` accept a table shape. For grouped tables, count `Depth` from 0 at the root. The list of lines is at depth 1 and line 7 is at depth 2. The minimum and default `Depth` are both 1.

```csharp
var treeMarkdown = comparison.RenderMarkdown(japanese with { Layout = new StructureLayout.Tree() });
var grouped = comparison.RenderHtml(japanese with { Layout = new StructureLayout.Grouped() });
var wide = japanese with { Layout = new StructureLayout.Flat(StructureTableShape.Wide) };
var vertical = japanese with { Layout = new StructureLayout.Flat(StructureTableShape.Long) };
var byLine = japanese with { Layout = new StructureLayout.Grouped(StructureTableShape.Wide) { Depth = 2 } };
```

`comparison.After.RenderHtml(wide)` lists the revised values. `comparison.RenderMarkdown(vertical)` lists changes in long format. Set `DifferencesOnly = false` to see unchanged values in a comparison.

- Nested and separate collections get separate tables, avoiding a Cartesian product. Long tables follow encounter order. When a nested collection intervenes, the remaining fields of the parent continue in another table.
- Wide tables use separate columns for different source fields even if their translations match. Giving a single line a different name for a field also creates a separate column for that label. To distinguish identically named columns, change their display names with `WithMember`.
- A wide table [distinguishes several kinds of empty cells](#when-a-wide-table-has-empty-cells). The renderer never rereads the original order to fill gaps.
- A wide table retains visible values to determine column headings and emits cells for gaps. Prefer long tables for sparse changes or when field labels often vary by line.

### When a wide table has empty cells

In the [amount and note example](../tests/RenderContracts/TableContent.cs), one amount changes from 15 to 20. Another line has an amount too, so the column remains on both sides. `DifferencesOnly = false` includes unchanged amounts and `InlineValues = false` keeps the before and after cells separate. To hide the amount on line 1, the test puts its path in `HiddenPaths`.

| Input and display settings | Before | After |
|---|---|---|
| Show the amount on both sides | 15 | 20 |
| Hide only the original amount | Not projected | 20 |
| Hide only the revised amount | 15 | Not projected |
| Hide the amount on that line on both sides | Hidden | Hidden |
| Add a line with amount 72 | Missing | 72 |
| Replace a null note with an empty string | (null) (null) | Empty string |

The Japanese output uses `未投影` (Not projected) for a cell whose source value exists but is visible only on the other side. Hiding the same path on both sides produces `非表示` (Hidden) for both cells. A line absent from the input produces `欠損` (Missing). The null cell includes both the formatted value and a status note. `空文字列` marks an empty string.

## Adjust a field's appearance

The [bilingual report](overview.md#display-one-comparison-in-two-languages) renders `comparison` with the `japanese` style. Set the display order of the shipping group for one table. Other reports can keep using the original style.

```csharp
var byShipping = japanese.WithMember<Order>(nameof(Order.Shipping), new() { Order = 1 });
var table = comparison.RenderMarkdown(byShipping);
```

- `WithMember` applies to every occurrence matching the declaring type and member ID. `WithPath` targets one original path. Translated names cannot serve as IDs.
- `new StructureLayout.Flat { UseFullPath = false }` displays just the field name. When showing parent names, set the separator with `StructureStyle.PathSeparator`. `Flatten` removes one displayed parent level and `FlattenSeparator` joins the parent and child names.
- Format lookup starts with the original path, then the [collection element](collection-display.md#format-dictionary-values-and-array-elements) or member, declared type, field default and common number format. Within a scope, a format for `StructureSide.Before` or `After` overrides the shared format.
- Use `StructureStyle.Labels` to localize the key heading (`Key`), root name (`Root`), separator between values (`InlineSeparator`) and status text such as `Hidden`, `NotProjected` and `Collapsed`.
- To write to a destination, use `comparison.WriteMarkdown(writer, japanese)` or `WriteHtml`. The caller closes the writer.

> A second `WithPath` or `WithMember` for the same target replaces all of its settings. For example, setting just `Label` after setting `Hidden = true` makes the item visible again. Put both settings in one `StructureItemStyle` or list the hidden path in `HiddenPaths`.

<a id="filter-lines-by-display-text"></a>

## Find elements by display text

Use [the Japanese style from the custom view](#build-a-custom-view). Comparing formatted text includes the number format in the condition.

Here `fields` is `Order.StructureFields` from the [selection example](selection.md).

```csharp
var lines = fields.Lines;
var display = japanese with { NumberFormat = "N2" };
var byText = lines.WhereDisplayValue(lines.UnitPrice, display, text => text == "100.00");
var byValue = lines.Where(lines.UnitPrice, amount => amount >= 100m);
```

`byText` uses the shared display format to match amounts that read “100.00”. `byValue` tests the original number. When comparing, a match on either side brings both versions into the comparison. You can see the price on line 7 drop from 100 to 50 even though 50 no longer matches.

## Reuse a selection later

Here `selected` is the selection of shipping, unit price and subtotal from the [order walkthrough](overview.md#choose-the-fields-to-compare). The price and subtotal both belong to line 7. You can restore a selection by key or position and display the results in another language. Filters that contain functions, such as `byText` and `byValue` above, cannot be saved. [Rebuild them when your application restarts](restart.md).

```csharp
var saved = selected.SaveSelection();
var restored = schema.RestoreSelection(saved);
var replay = restored.Compare(before, after);
```

> On positional record parameters, target the public property with `[property: StructureSchemaIgnore]`. Using `field:` targets the private backing field and leaves the public property in the schema. Even if `[StructureSchemaIgnore]` removes a value as a separate field, a value that also serves as `[StructureSchemaKey]` can appear in row headings and paths. Selecting it with `ByKey` includes the key in saved JSON. Choose identifiers that are safe to share.

Before reusing `saved` across releases, [check the definition and matching rules](restart.md). To share a report, [choose its format and layout](rendering.md).
