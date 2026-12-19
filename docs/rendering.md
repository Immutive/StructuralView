# Show old and new values and expand added elements

[日本語](rendering.ja.md) · [All guides](README.md)

A reviewer can read both quantities in a single cell. A printed report can put the quantities in separate columns. You can also choose how far to expand each new order line and which side determines the order of the lines.

## Render Markdown and HTML from one comparison

[Add the package](package-usage.md) to a console application. Replace `Program.cs` with this example and run it.

```csharp
using System;
using System.Globalization;
using Immutive.StructuralView;

var before = new Order([new(7, 1), new(8, 3)]);
var after = new Order([new(8, 5), new(7, 2), new(9, 4)]);
var comparison = Order.StructureSchema.Compare(before, after);

var review = new StructureLayout.Flat(StructureTableShape.Long)
{
    ComparisonOrder = StructureComparisonOrder.Before,
    InlineValues = true,
    ChangedSubtreeDepth = 1
};
var style = new StructureStyle
{
    UICulture = CultureInfo.GetCultureInfo("ja-JP"),
    Culture = CultureInfo.InvariantCulture,
    Layout = review,
    Labels = new StructureLabels { InlineSeparator = "⇒", Change = "判定" }
};
var display = comparison.ForDisplay(style);
Console.WriteLine(display.RenderMarkdown());

// Reuse the formatted values and change the columns, order and depth for print.
// 表示済みの値を再利用し、印刷時だけ列と順序、展開する深さを変える。
var print = review with
{
    ComparisonOrder = StructureComparisonOrder.After,
    InlineValues = false,
    ChangedSubtreeDepth = 0
};
Console.WriteLine(display.RenderHtml(print));

[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);
public sealed record Line([property: StructureSchemaKey] int Id, int Quantity);
```

<details>
<summary>Show the Markdown and HTML output</summary>

```text
| ルート | 項目 | 値 | 判定 |
| --- | --- | --- | --- |
| ルート | Lines | *グループ* ⇒ *グループ* | 順序変更 |

### Lines

| キー | 項目 | 値 | 判定 |
| --- | --- | --- | --- |
| 7 | Quantity | 1 ⇒ 2 | 変更 |
| 8 | Quantity | 3 ⇒ 5 | 変更 |
| 9 | 値 | *欠損* ⇒ *グループ* | 追加 |
| 9 | Id | *欠損* ⇒ 9 |  |
| 9 | Quantity | *欠損* ⇒ 4 |  |

<table><thead><tr><th scope="col">ルート</th><th scope="col">項目</th><th scope="col">変更前</th><th scope="col">変更後</th><th scope="col">判定</th></tr></thead><tbody>
<tr><th scope="row">ルート</th><td>Lines</td><td><em>グループ</em></td><td><em>グループ</em></td><td>順序変更</td></tr>
</tbody></table>
<h3>Lines</h3>
<table><thead><tr><th scope="col">キー</th><th scope="col">項目</th><th scope="col">変更前</th><th scope="col">変更後</th><th scope="col">判定</th></tr></thead><tbody>
<tr><th scope="row">8</th><td>Quantity</td><td>3</td><td>5</td><td>変更</td></tr>
<tr><th scope="row">7</th><td>Quantity</td><td>1</td><td>2</td><td>変更</td></tr>
<tr><th scope="row">9</th><td>値</td><td><em>欠損</em></td><td><em>グループ</em></td><td>追加 (省略)</td></tr>
</tbody></table>
```

The example uses Japanese headings. `判定` means the change status, `順序変更` means reordered, and `追加 (省略)` indicates an addition with its children collapsed.

</details>

The Markdown shows lines 7 and 8 in their original order, with quantity changes `1 ⇒ 2` and `3 ⇒ 5`. You can also see the quantity on line 9. The HTML shows lines 8 and 7 in their revised order with separate quantity columns. It stops at the point where line 9 was added. Both reports describe the same four entries in `comparison.Changes`. Adding line 9 counts once, changing two quantities accounts for two more changes, and swapping lines 7 and 8 accounts for one reorder.

## Reuse a display

For [the comparison in the first program](#render-markdown-and-html-from-one-comparison), `display = comparison.ForDisplay(style)` is the view to reuse. `ForDisplay` determines which items to show and resolves names, display keys, formatted values and translations. Call `RenderMarkdown` or `RenderHtml` on the result for a string. To write to a `TextWriter`, use `WriteMarkdown` or `WriteHtml` and close the writer yourself. None of these calls reads the input, formats values or looks up translations again. You can render a single tree, `display.Before` or `display.After` the same way. Rendering one side of a comparison includes only the items in that side of the display.

When rendering again, pass a `StructureLayout` to change the table shape or how much of an added branch to show. Omitting the layout reuses the original one. If the two sides have different styles, the after side supplies the default layout. The side preferred by `ComparisonOrder` supplies table headings and notes. Each side retains its own field names, values and path separators.

To change the language or which items are visible, apply another style to the original tree or comparison. For a single report, you can call `RenderMarkdown(style)` or its equivalent directly on that tree or comparison.

## Export the displayed report as JSON or XML

Starting with v0.4.0, call `RenderJson` or `RenderXml` to get a string. `WriteJson` and `WriteXml` write to a `TextWriter` that you own. Pass a `StructureStyle` when starting with a tree or comparison, or a `StructureLayout` to reuse an existing display. The two outputs below share one display.

```csharp
using System.Globalization;
using Immutive.StructuralView;

var quotes = StructureSchema.Define<Quote>("quotes", b =>
    b.Scalar("Price", q => q.Price));
var style = new StructureStyle { Culture = CultureInfo.InvariantCulture, UICulture = CultureInfo.GetCultureInfo("en") };
var display = quotes.Read(new Quote(125)).ForDisplay(style);
var layout = new StructureLayout.Flat();

Console.WriteLine(display.RenderJson(layout));
using var writer = new StringWriter();
display.WriteXml(writer, layout);
Console.WriteLine(writer.ToString());

record Quote(decimal Price);
```

```text
{"blocks":[{"type":"table","columns":["Item","Value"],"rows":[["Price","125"]]}]}
<report><table><columns><column>Item</column><column>Value</column></columns><row><cell>Price</cell><cell>125</cell></row></table></report>
```

JSON uses a `blocks` array. The XML document has a `report` root. Each block is an item (name, value and depth), a heading, a note or a table. Column titles and cells retain their order, even if titles repeat. Values such as `"125"` are formatted text. XML 1.0 cannot represent some control characters, so the XML writer replaces them with U+FFFD.

Hiding a field removes its own entry. Its value can still appear in a display key, a calculation or another label, and a note can count hidden changes. Check permissions before building the report. If writing fails, discard the partial output. Use [SaveSelection](restart.md) to store a choice of fields. The report cannot reconstruct a selection or the original typed values.

[Try all four formats](https://immutive.github.io/StructuralView/playground/?case=35) · [C# example](../site/Scenarios/Case35.cs) · [Check escaping, layouts and hidden fields](../tests/RenderContracts/StructuredReports.cs)

## Compare long and wide tables

Use a long table to put one field on each line. Use a wide table to scan the same field across elements. This separate `Program.cs` reads the original order once. `ForDisplay` fixes what to show. The only change between outputs is `shape`. To try it on a comparison, pass the layout to `display.RenderMarkdown(...)` in [the first example](#render-markdown-and-html-from-one-comparison).

```csharp
using System.Globalization;
using Immutive.StructuralView;

var before = new Order([new(7, 1), new(8, 3)]);
var view = Order.StructureSchema.Read(before).ForDisplay(
    new StructureStyle { UICulture = CultureInfo.GetCultureInfo("en-US") });
foreach (var shape in new[] { StructureTableShape.Long, StructureTableShape.Wide })
    Console.WriteLine(view.RenderMarkdown(new StructureLayout.Flat(shape)));

[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);
public sealed record Line([property: StructureSchemaKey] int Id, int Quantity);
```

```text
| Lines | Item | Value |
| --- | --- | --- |
| 7 | Id | 7 |
| 7 | Quantity | 1 |
| 8 | Id | 8 |
| 8 | Quantity | 3 |

| Lines | Id | Quantity |
| --- | --- | --- |
| 7 | 7 | 1 |
| 8 | 8 | 3 |
```

## Choose the layout and expansion depth

These settings apply to comparison tables in `StructureLayout.Tree`, `Flat` and `Grouped`. They leave single-input output and the display trees returned by `ForDisplay` unchanged.

| Setting | Behavior and defaults |
|---|---|
| `ComparisonOrder` | Defaults to `After`. Choose `Before` to preserve the original display order. An item unique to the other side goes just before the next matched item on that side or at the end if no match follows. Values always read from before to after. |
| `InlineValues` | When `true`, places both values in the same cell with `InlineSeparator` between them. Defaults to `true` for `Wide` tables and `false` otherwise. In `Wide`, setting it to `false` creates three columns per field for the old value, new value and change status. |
| `ChangedSubtreeDepth` | Depth 0 is the location of the addition, removal or structural change. The default `0` collapses its children. Use `1` to include direct children or `null` to expand the whole branch. Negative values are invalid. |

Count levels in the original logical tree. If a new line contains a shipping group that contains a fee, use a depth of at least 2 to show the fee. When you render the original comparison directly, the renderer skips formatting omitted descendants. When you render an existing display, the renderer chooses a subset of the items already formatted for the screen.

## Translate table headings and notes

Text set directly in `StructureLabels` takes priority. Use `ResourceResolver` for the remaining labels. If `resources` is your application's `ResourceManager`, use `new StructureLabels { ResourceResolver = resources.GetString }`. Keys consist of `RenderLabels.` followed by the property name, as in `RenderLabels.Item` or `RenderLabels.Added`. The resolver receives `UICulture`. If it returns `null`, the built-in labels are Japanese for `ja` and its regional variants and English for all other languages.

Count formats must include `{0}`. Use `CollapsedEventsFormat` for changes omitted by collapsing a branch, `HiddenChangesFormat` for hidden changes, `PartiallyVisibleChangesFormat` for partially visible changes and `UnrepresentedChangesFormat` for visible changes without a corresponding display node.

When the paths differ, `PathTransitionFormat` takes the before heading and path in `{0}` and `{1}` and the after heading and path in `{2}` and `{3}`. In a tree or grouped path table, if the preferred side has no item, `OtherPathFormat` uses `{0}` for the opposite heading and `{1}` for its path. Omitting a required placeholder raises `FormatException`.

[Display options](display.md) · [Tests for layout, depth and formatting](../tests/RenderContracts/ComparisonLayout.cs)
