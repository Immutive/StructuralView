# Overview and installation

[日本語](overview.ja.md) · [All guides](README.md)

Compare three values in two versions of an order. The shipping fee and the unit price on line 7 change, while its subtotal stays the same. Edit the order in the [Playground](https://immutive.github.io/StructuralView/playground/) or [run the example locally](#run-the-example).

**Use immutable, acyclic snapshots.** Create a new order for a revision. It can share unchanged objects and collections with the previous order. Keep keys stable and use deterministic, side-effect-free accessors and comparisons. [Why this matters](design.md) · [An immutable update](../tests/ChangeReuse/ImmutableInputs.cs)

## Add StructuralView to a project

Use the .NET 10 or 11 SDK for the **v0.4.0 release**. To start from an empty directory, follow the [v0.4.0 quick start](quick-start.md) from model to output.

| Check | Requirement for v0.4.0 |
|---|---|
| Target | The package contains a `net10.0` library. Applications targeting `net10.0` and `net11.0` are tested. |
| Build | Use SDK 10 for .NET 10 or SDK 11 for .NET 11. Generated members use C# 14 or later. |
| Model | Reference the package in the project declaring the model. Add `[GenerateStructureSchema("snapshot")]` and import `Immutive.StructuralView`. |

To work with nested collections and saved settings, follow the [matching tutorial](package-usage.md). You can also [build the package from source](#build-the-package-from-source).

### Install the published version

With [NuGet.org](https://www.nuget.org/packages/Immutive.StructuralView/0.4.0) enabled as a package source, run this command from your project directory. It keeps your existing package sources.

```sh
dotnet package add Immutive.StructuralView --version 0.4.0
```

**Local installation.** Save [Immutive.StructuralView.0.4.0.nupkg](https://github.com/Immutive/StructuralView/releases/download/v0.4.0/Immutive.StructuralView.0.4.0.nupkg) in `./packages` without extracting it. Append `--source ./packages` to restore only from that folder. If you need other feeds too, add the folder to `NuGet.Config` and run the command as shown.

**Rebuild the model and its consumers together when upgrading from v0.2.0.** Both assembly names changed. [Migration checklist](compatibility.md) · [Upgrading from v0.1.0](upgrade-0.2.md)

The library and the C# 14 source generator each embed debug symbols in their DLL. Enable Source Link in your debugger to view the source at the commit used for the build. [Verify the package](distribution.md)

<a id="what-changed-in-the-order"></a>

### Take snapshots of editable data

Copy each mutable child at the point you want to compare. Run this complete `Program.cs` in a new console project with the package installed. Each snapshot owns its lines. A further edit to 4 leaves the comparison at 2 → 3.

```csharp
using Immutive.StructuralView;
using System.Collections.Immutable;

var draft = new List<EditorLine> { new() { Quantity = 2 } };
Snapshot Freeze() => new(draft.Select(x => new Line(x.Quantity)).ToImmutableArray());
var before = Freeze();
draft[0].Quantity = 3;
var after = Freeze();
var diff = Snapshot.StructureSchema.Compare(before, after);
draft[0].Quantity = 4;
foreach (var change in diff.Changes)
    Console.WriteLine($"{change.Before?.Value} -> {change.After?.Value}");

public class EditorLine { public int Quantity { get; set; } }
[GenerateStructureSchema("snapshot")]
public record Snapshot(ImmutableArray<Line> Lines);
public record Line(int Quantity);
```

```text
2 -> 3
```

Keep the entire input acyclic and immutable until you finish reading the results. A record copy can share mutable children. For the [lifetime of computed values](design.md), include any tables that getters read.

## Find which fields changed

The [model and two orders](../tests/OrderExample/Order.cs) let us check the shipping fee, unit price and subtotal for line 7. The quantity doubles when the price halves, so the subtotal stays the same. Line 8 falls outside the selection.

| Field | Before | After | Result |
|---|---:|---:|---|
| Shipping fee | 1,200.00 | 1,500.50 | Changed |
| Line 7 unit price | 100 | 50 | Changed |
| Line 7 subtotal | 100 × 1 | 50 × 2 | Both 100 |

### Choose the fields to compare

![Select the unit price on line 7. Read returns a tree containing 50. Compare reports a change from 100 to 50.](order-view.svg)

A schema is a **logical tree** of scalar fields, groups and repetitions. You can select fields even when the collection is empty. Choose rows and columns when rendering a table. [Schemas and value trees](views.md)

The [complete example](../examples/OrderReview/Program.cs) uses `[GenerateStructureSchema("orders")]` on `Order` and `[StructureSchemaKey]` on each line's `Id`. The generator uses C# 14 static extension properties. You can leave `Order` as a regular record. [Import its namespace](../skills/structuralview/SKILL.md) when using the model from another project.

```csharp
var before = OrderCase.Before();
var after = OrderCase.After();

var schema = Order.StructureSchema;
var fields = Order.StructureFields;
// Follow line 7 by ID even if it moves to a different position.
// 明細が移動しても ID 7 の単価と小計を追跡する。
var line = fields.Lines.ByKey(7);
var selected = schema.Select(fields.Shipping.Cost, line.UnitPrice, line.Subtotal);

// These are two independent examples. After a comparison, use comparison.After to read the new values.
// 単独の読み取りと比較を両方試す。比較済みなら comparison.After から同じ値を読める。
StructureTree tree = selected.Read(after);
var comparison = selected.Compare(before, after);
```

Use `Order.StructureFields` to select fields with compile-time type checking. Replace `ByKey(7)` with `All()` for every line. In a collection matched by position, `ByIndex(0)` selects the first element. [Choosing a selection](selection.md)

<a id="read-one-order"></a>

### Read values from one snapshot

Follow the shipping and line branches from `tree.Root`. The values in `tree.Values` follow selection order, giving the shipping fee 1,500.50, unit price 50 and subtotal 100.

<a id="compare-two-orders"></a>

### Compare two snapshots

`comparison.Changes` contains two changes, the price and shipping fee. Use `comparison.Before` and `comparison.After` for the values on either side. For two trees already read with the same schema, call its `CompareTrees` method. [Find a price that fell below a filter threshold](selection.md#compare-with-a-previous-read)

## Display one comparison in two languages

[Compare the selected fields](#choose-the-fields-to-compare) once to get `comparison`. The unit price and shipping fee changed. The Japanese Markdown and English HTML show those same two changes. The [complete program](../examples/OrderReview/Program.cs) includes the input and formatting code.

```csharp
var ja = CultureInfo.GetCultureInfo("ja-JP");
var en = CultureInfo.GetCultureInfo("en-US");
var japanese = new StructureStyle { UICulture = ja, Culture = ja, PathSeparator = "・" };
var english = new StructureStyle { UICulture = en, Culture = en };
var markdown = comparison.RenderMarkdown(japanese);
var html = comparison.RenderHtml(english);
```

The [English HTML](../examples/OrderReview/order.html) shows two modified values. The groups are unchanged because the change belongs to each field within its group.

<table><thead><tr><th scope="col">Item</th><th scope="col">Before</th><th scope="col">After</th><th scope="col">Change</th></tr></thead><tbody>
<tr><th scope="row">Lines</th><td><em>Group</em></td><td><em>Group</em></td><td>Unchanged</td></tr>
<tr><th scope="row">Lines / 7</th><td><em>Group</em></td><td><em>Group</em></td><td>Unchanged</td></tr>
<tr><th scope="row">Lines / 7 / Unit price</th><td>100</td><td>50</td><td>Modified</td></tr>
<tr><th scope="row">Delivery</th><td><em>Group</em></td><td><em>Group</em></td><td>Unchanged</td></tr>
<tr><th scope="row">Delivery / Shipping fee</th><td>1,200.00</td><td>1,500.50</td><td>Modified</td></tr>
</tbody></table>

<details>
<summary>See the same comparison in Japanese Markdown</summary>

The last column marks the unit price (単価) and shipping fee (送料) as changed (変更).

| 項目 | 変更前 | 変更後 | 差分 |
| --- | --- | --- | --- |
| 明細 | *グループ* | *グループ* | 変更なし |
| 明細・7 | *グループ* | *グループ* | 変更なし |
| 明細・7・単価 | 100 | 50 | 変更 |
| 配送 | *グループ* | *グループ* | 変更なし |
| 配送・送料 | 1,200.00 | 1,500.50 | 変更 |

</details>

[Eight tree and table layouts (Japanese output)](../examples/OrderReview/tables.md) · [Control the layout](rendering.md)

### Choose the language and number format independently

On the model, `Display` identifies label resources and `DisplayFormat` specifies two decimal places for the fee. Set `UICulture` for labels and `Culture` for numbers.

| UI language | Number format | Field | Before | After |
|---|---|---|---:|---:|
| ja-JP | ja-JP | 配送・送料 | 1,200.00 | 1,500.50 |
| en-US | en-US | Delivery / Shipping fee | 1,200.00 | 1,500.50 |
| ja-JP | de-DE | 配送・送料 | 1.200,00 | 1.500,50 |

## Examples by task

Browse [all guides](README.md), including [dictionaries and sets](keys.md), [typed calculations](bulk-pricing.md), [saving and restoring screens](restart.md) and [changing the display](display.md). [Public types](public-types.md) · [Use cases and regression tests](use-cases.md)

## Versions and compatibility

Public APIs and behavior may change during v0. Pin your version and review the [upgrade notes](compatibility.md). Confirm that keys and matching policies still mean the same thing before restoring a saved selection. Recreate `ByKey` and `All` selections saved in format 1. [Restoration rules](keys.md#restore-a-saved-selection)

If you still use v0.2.0, see the [v0.2.0 package](https://github.com/Immutive/StructuralView/releases/tag/v0.2.0) and its [original installation guide in Japanese](https://github.com/Immutive/StructuralView/blob/v0.2.0/README.md).

## Build the package from source

From the repository root, use the SDK specified by [global.json](../global.json). On this branch the following command writes `Immutive.StructuralView.0.4.0.nupkg` to `artifacts/packages`.

```sh
dotnet pack src/StructuralView -c Release -o artifacts/packages
```

## Run the example

To run `examples/OrderReview`, clone [the repository](https://github.com/Immutive/StructuralView) first. The NuGet package supplies the library. The checkout supplies the example and its data.

Install the .NET 10 and 11 SDKs. Run this command from the repository root.

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0 -- artifacts/example
```

The example writes `order.md`, `order.html`, `tables.md` and `tables.html` to `artifacts/example`, replacing existing files with those names. [Verification](verification.md) · [Benchmarks](../benchmarks/README.md)

## License

[MIT License](../LICENSE) · Copyright (c) 2026 Immutive
