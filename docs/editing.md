# Edit an immutable value and validate it before saving

[日本語](editing.ja.md) · [All guides](README.md)

**Development preview**　[Comparing two values](quick-start.md) assumes you have both versions. What if someone is still typing? A blank input or a number outside the permitted range should leave your saved object valid.

## Check the first change

[Open the draft in the Playground](https://immutive.github.io/StructuralView/playground/?edit=draft). Parcel 7 starts with a unit price of 5 and a quantity of 1. Watch the saved column as you work.

| Action | Draft | Saved total |
|---|---|---|
| Add 1 to both fields | Price 6 × quantity 2 gives 12. Two fields changed. | 5 |
| Enter 0 for quantity and press Tab | A valid integer outside the range 1–999 blocks saving. | 5 |
| Correct the quantity to 2 and save in memory | The accepted value becomes the new reference. The differences disappear. | 12 |

Reload to restart. The left arrow undoes the previous action. The right arrow redoes it. The first batch counts as one action. In generated forms, the circular arrow next to a field restores just that field to its saved value.

## Use the same key to edit and compare

Apply `GenerateStructureSchema` and `GenerateStructureEdits` to the [model](../examples/EditingDomain/Shipment.cs). The excerpts reproduce the [Blazor demo](../site/Playground/EditingDemo.razor). Release v0.4.0 does not include editing. Run the model checks below on main. To run the UI locally, follow the [site build instructions](../site/README.md).

```shell
dotnet run --project tests/EditingContracts -c Release -f net10.0
```

```csharp
ShipmentEditSession edit = Shipment.StructureSchema.BeginEdit(shipment);
edit.EnableHistory(20);
edit.Batch(fields =>
{
    var row = fields.Parcels.ByKey(7);
    row.Quantity.Set(2);
    row.Price.Set(6m);
});
```

`ShipmentEditSession` is generated. Use `var` for local variables. To let Blazor own the session, use `<StructureEditor Schema="@Shipment.StructureSchema.Editor()" Value="@shipment" OnCommit="@Save" />`. Both validate declared rules by default. If you previously kept annotations on an unvalidated draft, opt out explicitly with `BeginEdit(shipment, validation: false)`.

**Show one issue in two languages.** Apply `[StructureDisplayResource(typeof(ShipmentText))]` to a [model](../examples/EditingDomain/Shipment.cs). Set a default with `[assembly: StructureDisplayResource(typeof(ShipmentText))]` and override it on individual types. Use matching keys in the [neutral](../examples/EditingDomain/ShipmentText.resx) and [Japanese](../examples/EditingDomain/ShipmentText.ja.resx) files.

| Use | Resource key | English example |
|---|---|---|
| Label | `Parcel_Quantity` | Quantity |
| Property attribute | `Parcel_Quantity_Range` | {0} must be between {1} and {2}. |
| Error or warning across fields | `DeliveryWindow_InvalidRange` | End must follow start |

`Range` receives the label, minimum and maximum. Rules use `Code` or the method name. Customize labels with `KeyPattern` or `StructureDisplayResourceKey`. Validation uses the type, member and attribute name without the Attribute suffix, or the type and rule code. Explicit DataAnnotations resource settings take precedence. Missing translations fall back to `Message`.

```csharp
edit.Fields.Window.Start.Set(30); // End = 20
var issue = edit.Validation!.Issues.Single();
var ja = CultureInfo.GetCultureInfo("ja-JP");
var en = CultureInfo.GetCultureInfo("en-US");
Console.WriteLine(issue.GetMessage(ja));
Console.WriteLine(issue.GetMessage(en));
```

`GetMessage` also works on individual `EditProblem` values without revalidating. Set End to 10 in the [form](https://immutive.github.io/StructuralView/playground/?edit=form) and switch languages. Blazor uses `Language`. WPF and WinForms use the culture supplied to the view.

`ByKey(7)` identifies the parcel even if it moves. One batch creates one history entry but two differences. Select only the two inputs to exclude the calculated total.

```csharp
if (!edit.HasInvalidInput && edit.Problems.Count == 0 &&
    edit.TryBuild(out var candidate, out _))
{
    var row = Shipment.StructureFields.Parcels.ByKey(7);
    var view = Shipment.StructureSchema.Select(row.Quantity, row.Price);
    var changes = view.Compare(edit.Original, candidate).Changes;
    Console.WriteLine(changes.Count());
}
```

## Decide when to block a save

- **Input format**　Enter `-` for quantity. The draft holds the incomplete text separately from the last valid number. `HasInvalidInput` remains true until the text parses.
- **Business rules**　Declare the allowed quantity with the model’s `Range` attribute. For rules involving two fields, try [start and end times](https://immutive.github.io/StructuralView/playground/?case=50&value=33). See [validation before and after construction](design.md#validate-a-time-window).
- **External state**　Your application checks stock and concurrent updates. A successful `TryBuild` does not authorize a save. Supply the [save callback](design.md#editing-an-immutable-shipment) to `CommitAsync`. The model it accepts and returns becomes the new reference.

## Change the inputs or presentation

| Try it | What to look for | C# and design |
|---|---|---|
| [Change input controls](https://immutive.github.io/StructuralView/playground/?edit=form) | Enter `1e-` for a price. The incomplete text survives a change of language or controls. | [Generated form](design.md#generate-a-blazor-editor) |
| [Open details from a table](https://immutive.github.io/StructuralView/playground/?edit=address) | Change the floor in Tokyo · HQ from 2 to 4. The summary stays the same but one change remains. | [Group column](design.md#open-details-from-a-group-column) |
| [Switch the comparison baseline](https://immutive.github.io/StructuralView/playground/?edit=compare) | A price of 8 matches Standard. It still differs from the saved price of 5. | [Comparison](../site/Playground/ComparisonDemo.razor.cs) |
| [Check stock](https://immutive.github.io/StructuralView/playground/?edit=draft) | Enable stock checks. Quantity 12 exceeds stock, and 7 allows saving. Simulate an external update to block saving again. | [Async validation](../site/Playground/EditingDemo.razor) |
| [Change insurance and service](https://immutive.github.io/StructuralView/playground/?edit=options) | Review shows both changes. | [Form setup](../site/Playground/GeneratedEditorDemo.razor) |

## Work across rows

| Try it | What to look for | C# and design |
|---|---|---|
| [Paste a range](https://immutive.github.io/StructuralView/playground/?edit=grid) | Copy the sample and paste at the price of Pen. The total goes from 16 to 22. From the initial state, pasting price 8 and fee 2 together changes neither. | [Permissions and batch updates](design.md#editing-a-filtered-table) |
| [Filter 10,000 rows](https://immutive.github.io/StructuralView/playground/?edit=large) | Sort prices from 5001 highest first. Set the first price to 31. Parcel 10000 leaves the table. Add one unit to it to see a subtotal of 62. | [Tracking a row](design.md#share-a-row-query-across-views) |
| [Find duplicate codes](https://immutive.github.io/StructuralView/playground/?edit=virtual) | Allow renaming and set the first code to P00002. Two errors appear. Change the code to Box to clear both. | [Off-screen rows](design.md#edit-off-screen-rows) |

## Share the data on Windows

To try the app without building it, open a successful main run in [Windows Playground](https://github.com/Immutive/StructuralView/actions/workflows/desktop-playground.yml?query=branch%3Amain). Sign in to GitHub, download `StructuralView-DesktopPlayground-win-x64` under Artifacts, extract the entire ZIP and start `DesktopPlayground.exe`. The Windows x64 .NET runtime is included. Both views edit the same data and save in memory. See `BUILD.txt` for the commit. Artifacts expire after 14 days. Anyone with write access can select main under Run workflow to rebuild.

The [Windows Playground](../examples/DesktopPlayground/Program.cs) changes the shipment price from 5 to 12 in WinForms and reverts it to 5 in WPF. Set it to 9 programmatically and save. The next reset restores 9. Run this on Windows. Append ` -- --check` for the automated check.

```shell
dotnet run --project examples/DesktopPlayground -c Release
```

The Windows check also filters 10,000 parcels to 50. On a separate tab, changing the last parcel to a price of 1 removes it from both grids. The WPF slider can still edit the same parcel. Nested products use forms in both frameworks. Their depot and product keys distinguish two products numbered 7.

In the same example, select two rows of prices and quantities. Paste 12 and 3, then 8 and 4 as one rectangle in WPF. The first total in WinForms becomes 36. Replacing the last 4 with x rejects the entire paste. [Edit a rectangle in a Windows grid](design.md#edit-a-rectangle-in-a-windows-grid)
