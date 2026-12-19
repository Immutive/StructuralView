---
name: structuralview
description: Select, read, compare and display fields in a .NET application using Immutive.StructuralView across assemblies. Restore saved selections after a model change.
---

# Use a generated schema from another assembly

[日本語](SKILL.ja.md) · [All guides](../../docs/README.md)

For an existing app, check the .NET, C# and package versions in both projects. Generate the schema in the model project. Reference that assembly from the application, then import its model namespace and `Immutive.StructuralView`. Use generated or handwritten definitions for Native AOT.

| Project | Reference | What happens there |
|---|---|---|
| `Models` | NuGet package | Import `Immutive.StructuralView`. Annotate the public model. The generator runs when this library builds. |
| `Review` | `Models` project and the same package version | Import `Models` and `Immutive.StructuralView`. Use the generated fields to follow line 7, from 100 to 50. |

Use `selected.Compare(before, after)` for two inputs. If you already have two independent `Read` results from the **same schema instance**, use [`CompareTrees`](../../docs/selection.md#compare-with-a-previous-read) to reuse them.

## Start with two empty projects

In an empty directory, install [v0.4.0 from NuGet.org](https://www.nuget.org/packages/Immutive.StructuralView/0.4.0) in both projects. Run all commands from that directory.

```sh
dotnet new classlib --name Models --no-restore
dotnet new console --name Review --no-restore
dotnet package add Immutive.StructuralView --project Models --version 0.4.0 --no-restore
dotnet package add Immutive.StructuralView --project Review --version 0.4.0 --no-restore
dotnet reference add Models --project Review
dotnet restore Review --source https://api.nuget.org/v3/index.json --no-http-cache
```

For [a local build](../../docs/overview.md#build-the-package-from-source) or [the GitHub release](../../docs/overview.md#install-the-published-version), put `Immutive.StructuralView.0.4.0.nupkg` in `./packages` and replace the URL after `--source` with `./packages`.

Replace `Models/Class1.cs`. Both records must be accessible to the caller. Each line ID is unique within its order.

```csharp
using Immutive.StructuralView;

namespace Models;

[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);

public sealed record Line([property: StructureSchemaKey] int Id, decimal? UnitPrice);
```

Replace `Review/Program.cs`. When composing definitions, add all fields before calling `Select`. Use a single comparison for the before and after values and both output formats. The entire input must be immutable and acyclic, including shared branches. Use stable keys and deterministic, side-effect-free read and comparison functions.

```csharp
using System.Globalization;
using Immutive.StructuralView;
using Models;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);
var schema = Order.StructureSchema;
var saved = schema.Select(Order.StructureFields.Lines.ByKey(7).UnitPrice).SaveSelection();
var selected = schema.RestoreSelection(saved);
var before = new Order([new(7, 100m), new(8, 25m)]);
var after = new Order([new(8, 40m), new(7, 50m)]);
var comparison = selected.Compare(before, after);

if (comparison.Changes.Single() is not { Kind: StructureChangeKind.Modified, Path: [_, { Key: 7 }, _] } ||
    comparison.Before.Values.Single().Value is not 100m ||
    comparison.After.Values.Single().Value is not 50m)
    throw new InvalidOperationException("選択した単価と変更件数が一致しません。");

var style = new StructureStyle { Culture = CultureInfo.InvariantCulture, UICulture = new("en-US") };
var screen = comparison.ForDisplay(style);
var price = screen.After.Values.Single();
var previous = screen.GetCounterpart(price);
if (previous?.Text != "100" || price.Text != "50" ||
    screen.RenderMarkdown() != comparison.RenderMarkdown(style) ||
    screen.RenderHtml() != comparison.RenderHtml(style))
    throw new InvalidOperationException("変更前後の表示を確認してください。");

// A missing line and a line with a null price have different statuses.
// 明細の欠損と、明細はあっても単価が未入力の場合を区別する。
var missing = selected.Read(new Order([])).Values.Single();
var empty = selected.Read(new Order([new(7, null)])).Values.Single();
if (missing.Status != StructureValueStatus.Missing ||
    empty is not { Status: StructureValueStatus.Present, Value: null })
    throw new InvalidOperationException("明細の欠損と単価の null を確認してください。");

Console.WriteLine($"{price.DisplayPath}  {previous.Text} → {price.Text}  {price.Status}");
```

```sh
dotnet run --project Review -c Release --no-restore
```

Line 8 changes price and the order of the lines changes, but the selection covers only the price of line 7. Expect one line of output.

```text
Lines / 7 / UnitPrice  100 → 50  Modified
```

## Migrate a saved selection

Keep the string from `SaveSelection()` intact. On the next run call `RestoreSelection(saved)` on the executable schema. Saving just the IDs loses placement and matching rules. Read values from `comparison.After.Values` even when no change was detected.

Follow the [migration example](../../docs/package-usage.md#restore-the-selection-after-a-restart) to compare definitions separately from restoring the selection. For format 1, review matching policies and rebuild `ByKey` and `All` selections. See [restoration rules](../../docs/upgrade-0.2.md) and [what to check when a definition changes](../../docs/restart.md).
