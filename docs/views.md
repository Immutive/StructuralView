# Read a tree of values with a schema

[日本語](views.ja.md) · [All guides](README.md)

[Start with three short C# examples](first-schema.md) to see the attribute, runtime configuration and a calculated field on the same record.

Shipping staff need the shipping fee. Accounting needs the amount on each order line. Define the fields for each task once and use the same definition for every order.

- A **schema**, `StructureSchema<Order>`, defines which fields to read, how to read them and which values count as equal.
- A **value tree**, `StructureTree`, is the result of applying the schema to one order. When you ask for the unit price of line 7 in the revised order, the tree reads the value 50.

The snippets come from the [complete schema composition example](../examples/ViewComposition/Program.cs). The [order model and sample data](../tests/OrderExample/Order.cs) supply `OrderCase.Before()` and `OrderCase.After()` for `before` and `after`. You can [run the example from the repository](#run-the-example) or [start with the package alone](package-usage.md).

![Select the unit price of line 7. Reading the revised order gives 50. Comparing both orders shows the price change from 100 to 50.](order-view.svg)

## Navigate nested collections

A schema is a logical tree with three kinds of field. A **scalar** (`Scalar`) holds one value. A **group** (`Group`) has named children. A **repeated field** (`Repeated`) has one element definition, which can contain further groups and repeated fields.

Consider the [example comparing packing quantities by shipment](../tests/SelectionContracts/Program.cs).

```text
Dispatch
└─ Shipments            Repeated (match by shipment ID)
   └─ Element           Group
      ├─ Id             Scalar
      └─ Packing        Group
         └─ Quantities  Repeated (match by position)
            └─ Element  Scalar
```

1. Inspect the definition before any data arrives with `GetFields()` and `GetFields(parent)`. The quantity definition stays the same whether there are zero shipments or a hundred.
2. Select the second quantity in shipment 7 with `Dispatch.StructureFields.Shipments.ByKey(7).Packing.Quantities.ByIndex(1)`. `Read` returns a tree of values for that dispatch.
3. `Compare` matches quantities within the same shipment even if the shipments change order. Here it reports one change from 2 to 5.
4. After `ForDisplay`, use `GetSourcePath()` on a display node to recover the original position. You choose rows and columns when you [render a table](display.md). Switching between long and wide layouts preserves the comparison and logical paths.

<a id="why-the-order-type-has-two-properties"></a>

## When to use the schema and the generated fields

Adding `[GenerateStructureSchema("orders")]` to the [order type](../tests/OrderExample/Order.cs) generates two C# 14 static extension properties. Choose one according to whether you need an operation or a field.

| Property | Purpose | Example |
|---|---|---|
| `Order.StructureSchema` | Read, compare or select part of an order | `Order.StructureSchema.Compare(before, after)` compares the entire order |
| `Order.StructureFields` | Refer to fields known at generation time by type and name | `Order.StructureFields.Lines.ByKey(7).UnitPrice` selects the unit price of line 7 |

From the same order type you can derive a schema for the shipping fee alone or one that adds a tax field. Each has type `StructureSchema<Order>`. `Order.StructureFields` exposes the fields known at generation time.

Upgrading a model that names generated helper types? [Check the migration steps](compatibility.md#upgrade-from-v020).

Follow line 7 from definition to value in the [order example](selection.md). `Lines.UnitPrice` describes a field common to all lines. `Lines.ByKey(7).UnitPrice` selects the element and field. `Select` makes a schema for that request. Reading the revised order returns 50.

To compare just the unit price of line 7, start with the field.

```csharp
var unitPrice = Order.StructureFields.Lines.ByKey(7).UnitPrice;
var schema = Order.StructureSchema.Select(unitPrice);
var comparison = schema.Compare(before, after);
```

1. `unitPrice` identifies the price on line 7. No amount has been read yet.
2. `schema` is a `StructureSchema<Order>` restricted to that unit price. You can still use the original schema. Add fields and configure rules before calling `Select`.
3. `comparison.Before` and `comparison.After` give you the value trees on either side. `comparison.Changes` reports the price change. To read only the revised order, use `schema.Read(after)`.

To switch languages, pass a different `StructureStyle` to the same `comparison`. Both sides are available without another call to `Read`.

### Field definitions and actual values

- For a field picker, use `schema.GetFields()` for top-level definitions and `schema.GetFields(parent)` for immediate children. This also finds fields you added to the schema at runtime.
- To display a specific order, call `StructureTree tree = schema.Read(order);` and navigate the [value tree](tree.md) through `tree.Root.Children`. Use `tree.Values` to process the values in sequence.

`Order.StructureFields` provides shortcuts to the generated definitions. The property itself stores no fields or values. Refer to a runtime addition using the field returned when you added it or look it up on the extended schema.

<a id="add-tax-to-a-line"></a>

## Add a calculated field to each element

The [example](../examples/ViewComposition/Program.cs) calculates tax as 10% of the line subtotal. Tracking line 7 by position could pick up another line after a reorder. Here the matching key is `Line.Id`.

| Line 7 | Before | After | Result |
|---|---:|---:|---|
| Unit price | 100 | 50 | Changed |
| Quantity | 1 | 2 | Outside the selection |
| Tax | 10 | 10 | Unchanged |

### Share the same extension between source generation and reflection

The [complete program](../examples/ViewComposition/Program.cs) adds tax to the lines of an [order](../tests/OrderExample/Order.cs). Both versions pass the schema, the collection and the price field to `WithTax`. To try changing only how you build a schema, [use the same report with three definitions](schema-sources.md).

```csharp
var generated = Order.StructureSchema;
var items = Order.StructureFields.Lines;
var generatedSelection = WithTax(generated, items.Source, items.UnitPrice);
var reflected = StructureSchema.From<Order>("orders");
var lines = reflected.GetRepeat<Line>(nameof(Order.Lines));
var reflectedSelection = WithTax(reflected, lines, lines.Element.GetField<decimal>(nameof(Line.UnitPrice)));
```

Both schemas have type `StructureSchema<Order>`. `items.Source` exposes the definition behind the generated property through the common API. Pass generated fields to the generated schema and reflected fields to the schema that produced them. To transfer a selection between independently built schemas, use matching IDs and compatible definitions, then verify the transfer by [saving and restoring the selection](display.md#reuse-a-selection-later).

**Development build.** Return the field from the callback and receive it in `out var tax`. Return a tuple for several fields. Use the same pattern for root fields and [manual definitions](../site/Scenarios/Case02.cs). With `Define`, type the lambda parameter as `(StructureBuilder<Stock> b)` so the compiler can infer the type of `out var lots`. Omit `out` if you only need the schema.

```csharp
static StructureSchema<Order> WithTax(StructureSchema<Order> source, StructureRepeat<Order, Line> lines,
    StructureField<Line, decimal> unitPrice)
{
    var row = lines.ByKey(7);
    var price = row.Get(unitPrice);
    var extended = source.Extend(lines, "tax", b =>
        b.Scalar("Tax", line => line.Subtotal * 0.10m), out var tax);

    if (source.GetDescendants().Any(field => field.MemberId == "Tax") ||
        !extended.GetDescendants().Any(field => field.MemberId == "Tax"))
        throw new InvalidOperationException("拡張したスキーマだけに税額が必要です。");
    return extended.Select(price, row.Get(tax));
}
```

`Extend` runs the definition callback immediately, giving you `tax` as a handle to the new field. The calculation runs only when that line's tax is needed. The same selection can include the original unit price and the newly added tax.

<a id="create-a-quote-without-the-subtotal"></a>

### Define a schema without a calculated field

For a quote, use the same order, omit the line subtotal and calculate tax per unit as 10% of the unit price. In the [complete program](../examples/ViewComposition/Program.cs), `items` is `Order.StructureFields.Lines` and `before` and `after` are the original and revised orders.

```csharp
var quote = Order.StructureSchema.Transform(items, line => line
    .Without(items.Subtotal)
    .Extend(b => b.Scalar("Tax", x => x.UnitPrice / 10)));
var quoteLines = quote.GetRepeat(items.Source);
var tax = quoteLines.Element.GetField<decimal>("Tax");
var tax8 = quote.Select(quoteLines.ByKey(8).Get(tax));
var saved = tax8.SaveSelection();
var revised = quote.RestoreSelection(saved).Compare(before, after);
var difference = revised.Changes.Single();
```

On line 8, the price rises from 25 to 40, so the tax per unit rises from 2.5 to 4. The calculation skips line 7.

| Goal | Operation | Effect on the quote |
|---|---|---|
| Change the definition | Use `Transform` to get the line definition and apply `Without` and `Extend` | The original order keeps the subtotal. Only the quote has the new tax field. |
| Limit what you read | Call `Select` after composing the schema | Read and compare just the tax on line 8. The other definitions remain available. |
| Change the display | Set `Hidden` in the [display style](display.md) | The values and changes remain accessible. Exclude sensitive values before retrieval. |

`GetRepeat(items.Source)` retrieves the transformed list. With reflection, use `quote.GetRepeat<Line>("Lines")`. Look up an existing group with `GetGroup<TGroup>` or a scalar with `GetField<TValue>`. The corresponding builder methods are `Group`, `Repeat` and `Scalar`.

`Transform` works on an immediate child that is a group, a list of objects or a dictionary with object values. It changes just that occurrence. The callback takes the existing definition and returns a derived one. It runs once while the schema is built.

For example, when the [same product type occurs in a list and a dictionary](../tests/StructuralView.ViewKeys/CollectionKeys.cs), removing the price from the dictionary value leaves the list's price intact. Even if the product number carries `StructureSchemaKey`, the dictionary still uses its own keys.

- `Without` removes an immediate scalar child. A key omitted from the values still participates in matching and paths. You cannot register the removed ID again at the same level of the derived definition. Restoring a selection that includes the subtotal fails on the quote.
- Apply `Without` and `Transform` before calling `Extend` with a separate extension ID or using `MapSource`. An `Extend` call without an ID, as above, still allows subsequent transforms. The library does not support transforming a recursive definition built by reflection or replacing the self-referencing branch itself.

### Use a model without attributes

In the [complete program](../examples/ViewComposition/Program.cs), `plainBefore` has lines 7 and 8, in that order. In `plainAfter`, line 8 comes first. Track line 7 by ID to see its price change from 100 to 50.

```csharp
sealed record PlainOrder(IReadOnlyList<PlainLine> Lines);
sealed record PlainLine(int Id, decimal UnitPrice, int Quantity);
```

`StructureSchema.From<PlainOrder>("positional-orders")` reads public members. An `Id` property alone does not imply a key. After a reorder, `ByIndex(0)` points to line 8 where it previously pointed to line 7.

To follow line 7 across the reorder, use `WithKey` to change the list's matching rule. You can still select by position on the original schema.

```csharp
var positional = StructureSchema.From<PlainOrder>("positional-orders");
var rows = positional.GetRepeat<PlainLine>(nameof(PlainOrder.Lines));
var id = rows.Element.GetField<int>(nameof(PlainLine.Id));
var keyed = positional.WithKey(rows, id, policyId: "order-line-id");
var line7 = keyed.GetRepeat(rows).ByKey(7);
var unit = keyed.Select(line7.Get(rows.Element.GetField<decimal>(nameof(PlainLine.UnitPrice))));
```

`unit.Compare(plainBefore, plainAfter)` returns the price change from 100 to 50. See [matching keys and saved settings](keys.md) for generated schemas and changes to matching rules.

To choose the fields in the order yourself, use `Define` and `Repeat`. Here the parent reads each line using a separate schema that adds tax.

```csharp
var reflectedLine = StructureSchema.From<PlainLine>("line").Extend(b => b.Scalar("Tax", Tax));
var plainComparison = SelectById(reflectedLine).Compare(plainBefore, plainAfter);
```

```csharp
static decimal Tax(PlainLine line) => line.UnitPrice * line.Quantity * 0.10m;

static StructureSchema<PlainOrder> SelectById(StructureSchema<PlainLine> item)
{
    var schema = StructureSchema.Define<PlainOrder>("plain-orders", b =>
        b.Repeat(nameof(PlainOrder.Lines), order => order.Lines, line => line.Id, item));
    var row = schema.GetRepeat<PlainLine>(nameof(PlainOrder.Lines)).ByKey(7);
    return schema.Select(row.Get(item.GetField<decimal>(nameof(PlainLine.UnitPrice))),
        row.Get(item.GetField<decimal>("Tax")));
}
```

A parent built with `Define` includes the fields you register. If you also need shipping, register it too. To keep shipping on an existing parent, use `WithKey` to target just the list. Use `WithComparer` to define equality for a scalar.

### Reuse a selection across versions

`SaveSelection` records the selected fields and how each list on the way to those fields matches its elements. `RestoreSelection` checks the saved selection against the current definition. To review changes to the whole definition, compare the results of `ExportStructure`. Both mechanisms use the application's `policyId`. See [restoring older settings and handling an omitted ID](keys.md#restore-a-saved-selection).

### Choose labels and formatting at runtime

The [program](../examples/ViewComposition/Program.cs) compares two [orders without attributes](#use-a-model-without-attributes) and stores the result in `plainComparison`. Keep the formatted price at `50.00` in both languages. Only the field label changes between `Unit price` and `単価`.

```csharp
var price = new StructureItemStyle
{
    Label = culture => culture.TwoLetterISOLanguageName == "ja" ? "単価" : "Unit price"
}.WithFormat<decimal>((value, culture) => value.ToString("N2", culture));
var style = new StructureStyle { Culture = CultureInfo.GetCultureInfo("en-US") }
    .WithMember<PlainLine>(nameof(PlainLine.UnitPrice), price);
var japanese = plainComparison.RenderMarkdown(style with { UICulture = CultureInfo.GetCultureInfo("ja-JP") });
var english = plainComparison.RenderMarkdown(style with { UICulture = CultureInfo.GetCultureInfo("en-US") });
```

The settings affect presentation only. Keys and comparison results remain the same. If you can edit the model, use the standard [Display and DisplayFormat attributes](display.md) for defaults.

<a id="share-a-price-lookup"></a>

## Reuse one value across calculations

Freeze the price list before comparison. For example, give each revision an immutable lookup keyed by its price-list version and product ID. Retain that version with the order for replay. A lazy calculation may run when a user opens details hours later. Reading the live database or clock then can change the answer. [What the lookup benchmark measures](../benchmarks/price-sharing.md)

Suppose a price comes from a price list. If each of three `Scalar` fields looks it up independently, reading the unit price, total and tax takes three lookups for the same price.

The application defines [`PricedLine`](../examples/ViewComposition/PricedLine.cs) with a `Lazy<decimal>` unit price. The total defined by `Scalar` and the tax added by `Extend` share that price. `MapSource` creates a fresh `PricedLine` when evaluating an original line.

```csharp
var amounts = PricedLine.Define();
var prices = amounts.MapSource<Line>(line => new PricedLine(line, Lookup));
var quantity = prices.GetField<int>("Quantity");
```

In the [example](../examples/ViewComposition/Program.cs), `Lookup` counts calls and returns the line's unit price in place of a price list lookup. Reading just the quantity with `prices.Select(quantity)` makes zero calls. For a quantity of 2, `prices.Read(input)` and the subsequent display of the same result produce the following output. The unit price is 100, the total is 200, the tax is 20.00 and there was just one lookup.

```text
単価 100、金額 200、税額 20.00、価格表の参照 1 回
```

A separate `Read` looks up the price again. In the [list comparison example](../tests/SelectionContracts/Program.cs), the parent's `Repeat` converts lines to `PricedLine` and uses `amounts` as its child definition. Selecting line 7 with `ByKey(7)` does one price lookup for that line on each side. This particular example creates a `PricedLine` for every line. Account for that cost on large orders.

The application owns the calculation and rounding rules. To detect a rule change, include a version in `calculationId`, update it whenever the rule changes and compare the old and new definitions. `RestoreSelection` restores a selection on a schema provided by the application. It does not store the calculation itself.

## Run the example

Install the [required SDK and runtimes](verification.md#standard-verification) and run the command from the repository root. On line 7 the price falls from 100 to 50 while the tax stays at 10.

```sh
dotnet run --project examples/ViewComposition -c Release -f net10.0
```

> When calling generated properties from another namespace, import the model's namespace with `using`. If a type or existing member name conflicts with `StructureFields` or `StructureSchema`, both entry points move to the generated class. For a conflict on `Order`, use `OrderStructure.Schema` and `OrderStructure.StructureFields`. Reflection examples require runtime type metadata and dynamic code generation.

If a caller still cannot find a generated field, [check the references and visibility of both projects](../skills/structuralview/SKILL.md).
