# Switch views and find missing translations

[日本語](display-defaults.ja.md) · [All guides](README.md)

A customer sees the estimate without shipping. Staff see the shipping fee too. Both views use one comparison. You can check for missing French translations before receiving any estimates.

The [example comparing generated, reflection-based and handwritten schemas](../tests/DisplayContracts/DisplayDefaults.cs) also covers nested lines, dictionary keys and recursive parts. Run it from the repository root.

```sh
dotnet run --project tests/DisplayContracts -c Release -f net10.0
dotnet run --project tests/DisplayContracts -c Release -f net11.0
```

<a id="show-an-estimate-in-two-views"></a>

## Show the same data in two views

[Set up a console project](package-usage.md) and add `<RootNamespace>OrderExample</RootNamespace>` inside the project's `<PropertyGroup>`. Put the [default English](../tests/DisplayContracts/EstimateLabels.resx), [Japanese](../tests/DisplayContracts/EstimateLabels.ja.resx) and [French](../tests/DisplayContracts/EstimateLabels.fr.resx) resource files in the project root. Replace `Program.cs` with the following code.

```csharp
using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using Immutive.StructuralView;

namespace OrderExample;

[GenerateStructureSchema("estimate")]
[StructureDisplayResource(typeof(EstimateLabels), KeyPattern = "{Type}_{Id}")]
internal sealed record Estimate(
    [property: StructureSchemaMemberId("Net"), DisplayFormat(DataFormatString = "{0:N2}")]
    decimal Amount,
    [property: StructureDisplayResourceKey(nameof(EstimateLabels.Freight)), StructureDisplay(Hidden = true)]
    decimal Shipping,
    [property: StructureDisplayOrder(-1), DisplayFormat(DataFormatString = "{0:N2}")]
    decimal Tax);

internal static class EstimateLabels
{
    public const string Freight = nameof(Freight);
}

internal static class Program
{
    public static void Main()
    {
        var schema = Estimate.StructureSchema;
        var fr = CultureInfo.GetCultureInfo("fr");
        // Check the exact language file before any estimates arrive.
        // 入力がなくても、言語別ファイルにない翻訳を調べられる。
        var missing = schema.GetMissingTranslations(fr);
        Console.WriteLine("フランス語の不足　" + string.Join("、", missing.Select(x => x.Key)));

        var before = new Estimate(1000m, 100m, 110m);
        var after = new Estimate(1200m, 200m, 140m);
        var comparison = schema.Compare(before, after);

        var customer = new StructureStyle
        {
            UICulture = CultureInfo.GetCultureInfo("ja-JP"),
            Culture = CultureInfo.InvariantCulture
        };
        // Keep the customer style and show shipping only in the staff view.
        // 購入者用の設定はそのまま使い、社内画面でだけ送料を表示する。
        var staff = customer.WithMember(Estimate.StructureFields.Shipping, new() { Hidden = false });
        var originalOrder = customer with { UseDefaultPlacement = false };
        var raw = customer with { UseDefaults = false };
        foreach (var style in new[] { customer, staff, originalOrder, raw })
        {
            var view = comparison.ForDisplay(style);
            Console.WriteLine(string.Join("、", view.After.Values.Select(n => n.Name + " " + n.Text)));
        }
        Console.WriteLine("変更は " + comparison.Changes.Count() + " 件");
    }
}
```

```text
フランス語の不足　Freight、Estimate_Tax
税額 140.00、商品代 1,200.00
税額 140.00、商品代 1,200.00、送料 200
商品代 1,200.00、送料 200、税額 140.00
Net 1200、Shipping 200、Tax 140
変更は 3 件
```

The first line lists the missing French keys. Read the next four lines in order.

1. `customer` uses the model defaults. Tax appears first and shipping stays hidden.
2. `staff` overrides visibility for shipping alone.
3. `originalOrder` uses declaration order and shows shipping, with translated labels and number formats.
4. `raw` also turns off the label and format defaults. Reuse `customer` to return to the original display.

All four views keep the three changes, including `$.Shipping`. The logical tree and saved selection stay the same. Keep the input immutable while using the results. Enforce access control in your app because the original result retains hidden values.

## Declare labels and resource keys

Apply `StructureDisplayResource` to the declaring type to translate the names of its fields or enum values. To set an assembly default, use `[assembly: StructureDisplayResource(typeof(EstimateLabels))]`. The declaration on a type takes priority. The fully qualified name of the resource type must match the base name of the embedded resources.

| Key pattern | Key for the net amount |
|---|---|
| `{Type}_{Member}` (default) | `Estimate_Amount` uses the C# member name. |
| `{Type}_{Id}` | `Estimate_Net` uses the member ID used for persistence. |
| `{Namespace}_{Type}_{Member}` | `OrderExample_Estimate_Amount` replaces periods in the namespace with underscores. |

Shipping uses the shared key `Freight`, set with `StructureDisplayResourceKey`. Set the attribute's `ResourceType` to look up that key in another resource. If two automatically generated keys collide within a resource, change the pattern or explicitly assign a shared key to the fields.

`StructureDisplayName` and .NET's `Display(Name = ...)` take precedence over an automatically generated name. They cannot be combined with an explicit resource key. Setting only `Order` on `Display` leaves translation in effect.

## Check for missing translations and handle fallback

In the [quick start](quick-start.md#name-fields-with-resources), English is the default in `Labels.resx`. Pass `CultureInfo.InvariantCulture` to check that file and `CultureInfo.GetCultureInfo("ja")` for `Labels.ja.resx`. Checking `"en"` requests a separate English file, even when the default labels display correctly.

`GetMissingTranslations(language)` scans the full schema before selection. It reports each missing `ResourceType` and `Key` pair once. It covers nested groups, repetitions, hidden fields, enum values, enum dictionary keys and label separators. Recursive declarations require no depth limit. The check needs no input and does not invoke display callbacks.

**To check validation messages in the development version**, reference `Immutive.StructuralView.Validation` and call `schema.GetMissingTranslations(ja, includeValidation: true)`. [Example 33](../site/Scenarios/Case33.cs) reports both the missing fee label and the missing `[Range]` message `Delivery_Cost_Range`. No model or rule execution is required.

Errors and warnings declared with DataAnnotations and `StructureRule` use the same type or assembly `StructureDisplayResource` as validation. Explicit `ErrorMessageResourceType` and `ErrorMessageResourceName` take precedence. Pass keys chosen at runtime after the Boolean argument. When trimming, preserve model members, validation attributes and rule methods. See the [message checks](../tests/ValidationContracts/TranslationAudit.cs).

To reuse output headings in a field list, pass `StructureLabels` to `field.GetDisplayName(ja, labels)` in the development version. Roots, dictionary keys and items without a corresponding model member use explicit `Root`, `Key` and `Item` overrides first, then `RenderLabels.*` through `ResourceResolver`, then built-in names. [Example 41](../site/Scenarios/Case41.cs) shows items as `[]`.

A key marked `[StructureSchemaKey, StructureSchemaIgnore]` can still provide an element heading. The check includes its enum translations even though the field is excluded. In the [rate card example](../tests/DisplayContracts/DisplayDefaults.cs), `VerifyEnumLabels` checks both the key displayed as `特別` (Special) in Japanese and values in `ChargeKind[][]`. With a handwritten schema, pass the function that supplies the key heading to `keyLabel` on `Repeat` or its equivalent and register the resource keys to check through `WithDisplayDefaults`.

| Culture checked | Missing keys | Labels shown for net amount, shipping and tax |
|---|---|---|
| `CultureInfo.InvariantCulture` | None | Amount, Shipping, Tax |
| `ja` | None | 商品代, 送料, 税額 |
| `fr` | `Freight`, `Estimate_Tax` | Montant, Shipping, Tax |
| `ja-JP` | `Estimate_Net`, `Freight`, `Estimate_Tax` | 商品代, 送料, 税額 |

The check looks only at the requested culture's file. It counts whitespace-only field names as missing. At display time, .NET can fall back to the parent culture and then the default resource. If there is no translation, the original member name is displayed. For Japanese translations shared through `ja`, check `ja`.

For .NET's `Display(ResourceType = ...)`, the check uses `Name` as the key. If a property looks up a different key or your application supplies its own headings, pass extra `StructureResourceKey` values after the language argument to `GetMissingTranslations`. The library cannot infer keys used inside arbitrary functions. In a handwritten schema, give `builder.WithDisplayDefaults` the keys to check and pass each field's display function to `label`. See the [handwritten example](../tests/DisplayContracts/DisplayDefaults.cs).

To check the neutral resource file during source generation, add `<ItemGroup><AdditionalFiles Include="EstimateLabels.resx" /></ItemGroup>` to the project file. Use the resource type's name for the file. The generator reports `SVGEN003` for missing keys, duplicate keys, multiple files with the same name or invalid XML. See the [generator tests](../tests/StructuralView.GeneratorTests/DisplayResourceContracts.cs).

When publishing with Native AOT and keeping translations in another project, [check that the language resources are included](verification.md#include-translations-from-another-project).

## Change display hierarchy and order

In the [estimate with lines](../tests/DisplayContracts/DisplayDefaults.cs), `Offer.Total` holds the estimate, `Offer.Lines` holds the lines and `Offer.Rates` holds a dictionary of rates.

| Model attribute | Display effect | Override for one view |
|---|---|---|
| `StructureDisplay(Hidden = true)` | Hide shipping. | `Hidden = false` |
| `StructureDisplayOrder(-1)` | Show tax first. | `ClearOrder = true` |
| `StructureDisplay(Flatten = true)` | Omit the total group and show its children. | `Flatten = false` |
| `StructureDisplay(CollectionDisplay = StructureCollectionDisplay.List)` | Show line 7 as 0 when it is first. | `CollectionDisplay = StructureCollectionDisplay.Original` |
| `StructureDisplay(CollectionDisplay = StructureCollectionDisplay.Entries)` | Display rate keys and values separately. | `CollectionDisplay = StructureCollectionDisplay.Original` |

When flattening, set `FlattenSeparator = "/"` and `FlattenSeparatorKey = nameof(EstimateLabels.Join)` to prefix the children with the total group's name. The Japanese separator translates to an empty string, giving `合計商品代`. French has no translation for the separator, so it uses `/` and displays `Total/Montant`. Both refer to `$.Total.Net`. Use `FlattenSeparatorResourceType` to change the resource type. A view's `FlattenSeparatorProvider` receives the UI culture. Returning `null` uses the fixed separator or a period if none was specified.

Each setting starts with the attribute default. `WithType` can override it, `WithMember` takes precedence over `WithType`, and `WithPath` has the highest priority. Target the group with `Offer.StructureFields.Total.Source` and the lines with `Offer.StructureFields.Lines.Source`. Set `UseDefaultPlacement = false` to keep the default names and formats while ignoring default placement. `UseDefaults = false` disables the default names and formats as well.

For the labels and values inside a list, [choose how to display each element](collection-display.md).
