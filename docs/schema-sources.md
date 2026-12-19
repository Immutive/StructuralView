# Build the same schema with attributes, reflection or code

[日本語](schema-sources.ja.md) · [All guides](README.md)

**Change how you build the schema and keep the same comparison and reporting code.** The [quick start app](quick-start.md#declare-the-model-and-compare-two-snapshots) has a name, limits and a collection of nodes. The timeout changed from 30 to 60 seconds and the port on `web` from 80 to 443. All three approaches report those two changes in English and Japanese.

| Stage | Compare everything | Focus on one field |
|---|---|---|
| Schema | A tree with a name, limits and nodes | The same tree |
| Selection (optional) | Use the whole tree | Select the port on `web` |
| View | Current values and two changes | Current port 443 and one change |

## Choose an approach for your model

| Your situation | How to build the schema | What you control |
|---|---|---|
| You can annotate the type | Generate it at build time from attributes | Mark the key property. The compiler checks generated field names and key types. |
| You want to discover public members at runtime | Read the structure and attributes through reflection | Keep public members available at runtime. Check trimming and Native AOT constraints. |
| You want your own rules for an existing type | Compose getters in C# | Supply field IDs, the matching key and label mappings. The compiler checks the getter types. |

**All three runs use the same annotated `App`.** The generator checks supported shapes at build time. `From` reads public members and the existing key and translation declarations at runtime. `Define` checks your getter types at compile time. You supply IDs, keys and labels and check their meaning with real inputs. For trimming and [Native AOT](verification.md#native-aot), test the published app. Prefer generated or explicit accessors where reflection metadata may be unavailable.

Cannot edit the model? Follow [the unannotated model](views.md#use-a-model-without-attributes) through `From` and `WithKey`, then [label its field with `WithMember`](views.md#choose-labels-and-formatting-at-runtime). Use [type rules](type-rules.md#defaults-by-declared-type-and-overrides-by-member) to share a rule across members. The quick start contains only the generated path. The download below includes all three.

[Download the project](https://immutive.github.io/StructuralView/assets/SchemaSources.zip) and extract it. With the .NET 10 or 11 SDK, run these commands alongside `FirstView.csproj`. The project includes the same immutable `App` and [two .resx files](quick-start.md#name-fields-with-resources) as the quick start.

```sh
dotnet run -- attributes
dotnet run -- reflection
dotnet run -- code
```

All three runs match the [quick start output](quick-start.md#check-the-output). Changing the language keeps the same node IDs for matching. Narrowing the selection changes the scope of the comparison.

## Swap the schema and keep the report

`Program.cs` uses the first argument to choose how to build a `StructureSchema<App>`. The first two options read the key attribute on `Node.Id` and the assembly's resource declaration. [DefineApp](#specify-getters-and-resource-keys-in-code) supplies both rules in code.

```csharp
StructureSchema<App> schema = args.FirstOrDefault() switch
{
    "attributes" => App.StructureSchema,
    "reflection" => StructureSchema.From<App>("app"),
    "code" => DefineApp(),
    _ => throw new ArgumentException("Choose attributes, reflection or code.")
};
```

For the full comparison, call `Report(schema, before, after)` directly. The same immutable inputs serve both languages.

```csharp
static void Report(StructureSchema<App> schema, App before, App after)
{
    var diff = schema.Compare(before, after);
    foreach (var language in new[] { "en", "ja" })
    {
        var culture = CultureInfo.GetCultureInfo(language);
        var style = new StructureStyle { UICulture = culture };
        var current = diff.After.RenderMarkdown(style);
        var changes = diff.RenderMarkdown(style);
        Console.WriteLine(current);
        Console.WriteLine(changes);
    }
}
```

`diff.After` shows the current state and `diff` shows changes. To adjust just what appears on screen, [customize the display after comparison](display.md).

## Optionally narrow the comparison

In the [sample project](#choose-an-approach-for-your-model), run `dotnet run -- code --web` to compare just the port on `web`. The `attributes` and `reflection` options also accept `--web`. The example uses this code just before calling `Report`.

```csharp
if (args.Contains("--web"))
{
    var nodes = schema.GetRepeat<Node>(nameof(App.Nodes));
    var port = nodes.Element.GetField<int>(nameof(Node.Port));
    schema = schema.Select(nodes.ByKey("web").Get(port));
}
```

`GetRepeat` and `GetField` look up fields in the chosen schema at runtime. Even when another node moves to the front, `ByKey("web")` follows the same node.

If you only use the generated schema, you can take a shortcut. Your editor can complete the field names and the compiler catches a misspelled `Port` or the wrong key type.

```csharp
var port = App.StructureFields.Nodes.ByKey("web").Port;
var selected = App.StructureSchema.Select(port);
```

Passing `selected` to `Report` gives the same output. Use generated fields with their own schema. To transfer a selection between independently built definitions, [restore a saved selection](keys.md#restore-a-saved-selection).

```text
- Nodes — *Group*
  - web — *Group*
    - Port — 443

| Item | Before | After | Change |
| --- | --- | --- | --- |
| Nodes | *Group* | *Group* | Unchanged |
| Nodes / web | *Group* | *Group* | Unchanged |
| Nodes / web / Port | 80 | 443 | Modified |

- ノード — *グループ*
  - web — *グループ*
    - ポート — 443

| 項目 | 変更前 | 変更後 | 差分 |
| --- | --- | --- | --- |
| ノード | *グループ* | *グループ* | 変更なし |
| ノード / web | *グループ* | *グループ* | 変更なし |
| ノード / web / ポート | 80 | 443 | 変更 |

```

## Specify getters and resource keys in code

`DefineApp` builds the child definitions first. It attaches them to the parent with `Group` and `Repeat`. The key getter is `x => x.Id`. Each `label` fetches a translation. `WithDisplayDefaults` registers the keys used to [check for missing translations](display-defaults.md#check-for-missing-translations-and-handle-fallback).

```csharp
static StructureSchema<App> DefineApp()
{
    static StructureResourceKey Key(string name) => new(typeof(Labels), name);

    var timeout = Key("Limits_Timeout");
    var limits = StructureSchema.Define<Limits>("Limits", b =>
        b.WithDisplayDefaults(new(), timeout)
         .Scalar(nameof(Limits.Timeout), x => x.Timeout, label: timeout.GetString));

    var id = Key("Node_Id");
    var port = Key("Node_Port");
    var node = StructureSchema.Define<Node>("Node", b =>
    {
        b = b.WithDisplayDefaults(new(), id, port);
        b.Scalar(nameof(Node.Id), x => x.Id, label: id.GetString);
        b.Scalar(nameof(Node.Port), x => x.Port, label: port.GetString);
    });

    var group = Key("App_Limits");
    var name = Key("App_Name");
    var list = Key("App_Nodes");
    return StructureSchema.Define<App>("app", b =>
    {
        b = b.WithDisplayDefaults(new(), group, name, list);
        b.Group(nameof(App.Limits), x => x.Limits, limits, label: group.GetString);
        b.Scalar(nameof(App.Name), x => x.Name, label: name.GetString);
        b.Repeat(nameof(App.Nodes), x => x.Nodes, x => x.Id, node, label: list.GetString);
    });
}
```

Even for the same type, matching by position changes what happens when nodes move. [Compare matching by key and position](https://immutive.github.io/StructuralView/playground/?case=48&value=50) to see why. To add a calculation to a schema you already have, [use Extend](first-schema.md#extend-a-generated-schema).
