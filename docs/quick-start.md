# Generate reports and compare changes in two languages

[日本語](quick-start.ja.md) · [All guides](README.md)

Declare your model and its translation resources. StructuralView generates a typed schema for the whole tree, including nested records and collections. One comparison supplies both the current report and the changes, in either language.

With the .NET 10 or 11 SDK, [download FirstView](https://immutive.github.io/StructuralView/assets/FirstView.zip), extract the files and run `dotnet run` in the folder with `FirstView.csproj`. It uses **release v0.4.0**. [Check the output](#check-the-output) or build the same example from scratch below.

## Add the package

Use `net10.0` or `net11.0` for this example and C# 14 or later for generated fields. [Check the target and SDK](overview.md) before adding the package.

In an empty directory, create a console app and install [StructuralView from NuGet.org](https://www.nuget.org/packages/Immutive.StructuralView/0.4.0). The package includes the source generator.

```sh
dotnet new console --name FirstView --no-restore
dotnet package add Immutive.StructuralView --project FirstView --version 0.4.0 --source https://api.nuget.org/v3/index.json
```

To use a local copy, save [Immutive.StructuralView.0.4.0.nupkg](https://github.com/Immutive/StructuralView/releases/download/v0.4.0/Immutive.StructuralView.0.4.0.nupkg) in `./packages` and replace the URL after `--source` with `./packages`.

<a id="select-and-compare-one-price"></a>

## Declare the model and compare two snapshots

**Freeze both snapshots.** Keep the entire graph acyclic and leave children and collections unchanged until you finish using the results. A record `with` can share children. `Compare` can read values on demand and reuse them later. Your app keeps the history. [Copy an editable model](overview.md#take-snapshots-of-editable-data).

Replace `FirstView/Program.cs` with this file. The application name is a single value (`Scalar`), the limits form a group (`Group`) and the nodes form a collection (`Repeated`). One attribute on `App` generates all three branches. A node keeps its ID when its position changes.

```csharp
using System.Collections.Immutable;
using System.Globalization;
using FirstView;
using Immutive.StructuralView;

[assembly: StructureDisplayResource(typeof(Labels))]

var before = new App("prod", new(30), [new("web", 80), new("db", 5432)]);
var after = before with
{
    Limits = new(60),
    Nodes = [new("web", 443), new("db", 5432)]
};

var diff = App.StructureSchema.Compare(before, after);
foreach (var language in new[] { "en", "ja" })
{
    var culture = CultureInfo.GetCultureInfo(language);
    var style = new StructureStyle { UICulture = culture };
    var current = diff.After.RenderMarkdown(style);
    var changes = diff.RenderMarkdown(style);
    Console.WriteLine(current);
    Console.WriteLine(changes);
}

[GenerateStructureSchema("app")]
record App(string Name, Limits Limits, ImmutableArray<Node> Nodes);
record Limits(int Timeout);
record Node([property: StructureSchemaKey] string Id, int Port);

namespace FirstView { public static class Labels; }
```

`Compare` uses the whole schema by default. `diff.After` gives you all current settings. `diff` gives you the changes. For a single snapshot, call `App.StructureSchema.Read(after)`. Use [selection](selection.md) only when you want to narrow the scope.

## Name fields with resources

`[assembly: StructureDisplayResource(typeof(Labels))]` sets the default resource for types in this assembly. Save these two files next to `Program.cs`. Each key is the type name and property name joined with an underscore. The marker type `FirstView.Labels` matches the project namespace and file name. StructuralView supplies the column headings and change labels.

**`Labels.resx`**

```xml
<?xml version="1.0" encoding="utf-8"?>
<root>
  <data name="App_Name"><value>Name</value></data>
  <data name="App_Limits"><value>Limits</value></data>
  <data name="App_Nodes"><value>Nodes</value></data>
  <data name="Limits_Timeout"><value>Timeout (s)</value></data>
  <data name="Node_Id"><value>ID</value></data>
  <data name="Node_Port"><value>Port</value></data>
</root>
```

**`Labels.ja.resx`**

```xml
<?xml version="1.0" encoding="utf-8"?>
<root>
  <data name="App_Name"><value>名前</value></data>
  <data name="App_Limits"><value>制限</value></data>
  <data name="App_Nodes"><value>ノード</value></data>
  <data name="Limits_Timeout"><value>待機時間 (秒)</value></data>
  <data name="Node_Id"><value>ID</value></data>
  <data name="Node_Port"><value>ポート</value></data>
</root>
```

## Check the output

Run this command from the directory containing the `FirstView` folder. The current report includes both nodes. In the comparison, the timeout goes from 30 to 60 seconds and the port for `web` goes from 80 to 443. The table also shows parent groups. Check the Change column.

```sh
dotnet run --project FirstView -c Release --no-restore
```

```text
- Limits — *Group*
  - Timeout (s) — 60
- Name — prod
- Nodes — *Group*
  - web — *Group*
    - ID — web
    - Port — 443
  - db — *Group*
    - ID — db
    - Port — 5432

| Item | Before | After | Change |
| --- | --- | --- | --- |
| Limits | *Group* | *Group* | Unchanged |
| Limits / Timeout (s) | 30 | 60 | Modified |
| Nodes | *Group* | *Group* | Unchanged |
| Nodes / web | *Group* | *Group* | Unchanged |
| Nodes / web / Port | 80 | 443 | Modified |

- 制限 — *グループ*
  - 待機時間 (秒) — 60
- 名前 — prod
- ノード — *グループ*
  - web — *グループ*
    - ID — web
    - ポート — 443
  - db — *グループ*
    - ID — db
    - ポート — 5432

| 項目 | 変更前 | 変更後 | 差分 |
| --- | --- | --- | --- |
| 制限 | *グループ* | *グループ* | 変更なし |
| 制限 / 待機時間 (秒) | 30 | 60 | 変更 |
| ノード | *グループ* | *グループ* | 変更なし |
| ノード / web | *グループ* | *グループ* | 変更なし |
| ノード / web / ポート | 80 | 443 | 変更 |

```

Change “Port” to “Port number” in `Labels.resx` and run the app again. The two changes stay the same. `UICulture` controls the language. Use `Culture` for number and date formats.

## Optional · Narrow the report with generated fields

To focus on one node in [Program.cs](#declare-the-model-and-compare-two-snapshots), replace the line that starts with `var diff =` with this block. Your editor can complete the generated fields, and the compiler checks the key type and member names. The current report now omits `db`. The two changes stay the same.

```csharp
var fields = App.StructureFields;
var schema = App.StructureSchema.Select(
    fields.Name,
    fields.Limits.Timeout,
    fields.Nodes.ByKey("web").Port);
var diff = schema.Compare(before, after);
```

## Next steps

- [Try reflection or handwritten code with the same model and reports](schema-sources.md)
- [Check translations and formatting](display-defaults.md) · [Export HTML, JSON and XML](rendering.md)
- [Change what you display](concepts.md) · [Choose fields at runtime or add calculations](first-schema.md) · [Track elements by ID](package-usage.md)
- [Upgrade from v0.3.0](compatibility.md#upgrade-from-v030) · [Try a reordered list in the Playground](https://immutive.github.io/StructuralView/playground/?case=48&value=50)
