# Restore selections for multiple screens after a restart

[日本語](restart.ja.md) · [All guides](README.md)

On the order screen, the user selects shipping and tax. On the shipping screen, they also configure a base fee by area and a rate per kilogram. What should the app save so it can reopen each screen?

**Restoring a selection only confirms that it can be resolved.** A price in a different currency might still resolve. For a model that can change, use this sequence.

1. Save the definition, application rule versions and selection separately.
2. Rebuild the complete schema. Compare the saved definition with `schema.ExportStructure(TypeId)`.
3. Stop on unexpected changes. Review IDs, units, meaning, keys and calculation rules. Keep the original setting.
4. Call `schema.RestoreSelection(saved)` only after accepting the differences. Check values and changes against known inputs. Save the verified result under a new name.

The order example uses a fixed schema version. The delivery example below checks the definition and stops on any change. [See an explicitly accepted field move](stable-ids.md).

| Screen | What the app supplies | What to save | Input after restart |
|---|---|---|---|
| Order | A fixed `totals-v1` schema defining shipping and tax | Field selection | Shipping, amount and tax rate |
| Shipping | The `parcels` schema and shipping calculation | Rule ID and version, base fees, rate per kilogram, extended definition and field selection | Area and weight |

**A saved definition lets you check the schema the application rebuilds.** The app supplies executable code such as getters, comparers and predicates. For a `Where` filter, save the user's filter inputs separately and rebuild the predicate when reopening. Calling `SaveSelection()` on a selection containing a predicate throws `NotSupportedException`. You can store selections as JSON or [split them into database columns](selection-parts.md).

## Read the settings in another process

Install the .NET 10 and 11 SDKs and run these commands from the repository root. Use an unused file name. The first command overwrites its destination.

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0 -- --save-screens screens.json
dotnet run --project examples/OrderReview -c Release -f net11.0 -- --restore-screens screens.json
```

The restored screens compare two sets of inputs and show the fields that changed.

```text
$.Tax  8 → 10
$.Fee  400 → 700
```

- The order amount is 100. The tax rate rises from 8% to 10% and shipping stays at 500. The rate comes from each order, so the app can reuse the schema.
- The shipping tariff charges ¥50 per kilogram. A local parcel weighing 2 kg costs ¥300 + ¥50 × 2 = ¥400. A remote parcel weighing 3 kg costs ¥550 + ¥50 × 3 = ¥700. This schema fixes the tariff when it defines the fee field, so the app must recreate the field with the saved tariff.

## Verify the tariff before restoring selections

In [SavedScreens.cs](../examples/OrderReview/SavedScreens.cs), `Save` writes the shipping definition before selection with `ExportStructure(TypeId).ToJson()` and both screens' selections with `SaveSelection()`. The outer file's `version` belongs to the app. The nested `StructuralView.Definition` and `StructuralView.Selection` documents each use format 2.

1. The app checks its settings version. `BuildParcel` accepts only version 1 of the registered `area-weight` rule and nonnegative charges. The app supplies the calculation.
2. Add the fee with `Parcel.StructureSchema.Extend`. Include the rule and its arguments in `calculationId`, here `area-weight/1/300/550/50`. Use type IDs such as `int64` that retain their meaning across releases.
3. Compare the saved and current shipping definitions. This app stops automatic restoration on any difference. If they match, restore both screens' selections.
4. Only now does the [screen code](../examples/OrderReview/ScreenExample.cs) pass in order and parcel data for comparison.

```csharp
var parcel = BuildParcel(Tariff);
var previous = StructureDefinitionSnapshot.FromJson(ParcelDefinition.GetRawText());
if (previous.Compare(parcel.ExportStructure(TypeId)).Count != 0)
    throw new InvalidDataException("配送項目または料金表が変わりました。設定を見直してください。");

return (Orders.RestoreSelection(OrderSelection.GetRawText()),
    parcel.RestoreSelection(ParcelSelection.GetRawText()));
```

To test a mismatch, copy `screens.json`. In the copy, change only `perKilogram` under `tariff` from 50 to 60. Repeat the restore command with the copy's file name. The program detects that the tariff conflicts with the saved definition and exits before displaying a calculation. Comparing definitions cannot detect a coordinated change to both the tariff and the definition. The app controls who can change settings and protects their storage.

Keep the old file and identify the step that failed.

- If a rule or definition check stops the process, compare the original version with the rules in use today.
- If selection restoration fails, [report the fields to reselect together](keys.md#report-invalid-requests-together).
- If a read returns `Missing` after successful restoration, [check whether the current input contains the requested line](keys.md#distinguish-a-changed-type-from-a-missing-order-line).

## Respond to schema changes in an app update

Here the saved definition describes the rules at the time of saving. Compare that snapshot with today's rebuilt schema before opening the saved screen. A data comparison needs a separate pair of inputs.

The order example can save just the selection because the app preserves the meaning of `totals-v1`. If that meaning may change, save and compare the order definition too, or update the schema ID to distinguish old settings.

| Change | Can the saved selection be restored as is? | How the app can respond |
|---|---|---|
| Only a display name or C# property name changes. The field ID, path, type and rules stay the same. | Yes | Continue if the definitions agree. |
| The parent changes, with a [stable field ID](stable-ids.md), unchanged repeat selectors and unchanged matching rules. | Yes | Check the new parent and the meaning of the field in the definition diff. |
| A field was removed, its ID changed, or a move changed its automatic ID. | No | Confirm the intended destination and select it in the current definition. |
| The same field changes type from `decimal` to `int`. | Possibly | Check the type ID, precision and display settings. |
| A calculation's `calculationId` changes. | Possibly | Pause automatic restoration. Review the calculation before migrating. |
| A list switches between positional and keyed matching or changes its `policyId`. | Requests depending on the old rule fail. | Check which lines to match and how, then select again. |
| A calculation changes but keeps the same rule ID. | Yes. Even a definition comparison misses this change. | Update the ID when semantics change. Test known inputs against expected results. |

The [migration test](../tests/SelectionContracts/Program.cs) `CheckRuleMigration` uses the saved tax field for line 7 from v0.2.0. If tax moves under `charges`, select it under the new parent and save the updated definition and selection together. If the rate fixed in the calculation drops from 10% to 8% without an ID change, the same input gives 8 instead of 10, yet the definition comparison reports zero differences.

In the [weighing screen example](../tests/SelectionContracts/OrderWeights.cs), one product can now appear on several lines. The screen switches from matching by product ID to matching by line ID. Both sets of IDs contain 7 and 8, but product 7 is on line 8. Reusing the old numbers would show the wrong weight. Restoration detects the policy change. The user confirms the line IDs and saves a new selection. The screen then detects a change from an unavailable weight to a scale error even though both display as `NA`.

## Audit rules and field IDs during upgrades

The [order upgrade example](../tests/SelectionContracts/UpdateAudit.cs) adds three application checks to the definition diff. Run `dotnet run --project tests/SelectionContracts -c Release -f net10.0` from the repository root.

1. **Product code comparison.** Register the comparer, comparison ID and expected case sensitivity together. Pass a `policyId` to `Equality` when declaring a rule for a type, member or element. To override a field locally, pass a comparison ID to `WithComparer`. You can then add meaning or a unit with `WithContract`. The comparison ID persists unless you explicitly replace it. A new comparer without an ID clears it. Check the ID and verify how the app treats `A` and `a`. For prices, test positive and negative values on both sides of the rounding boundary, including `1.004` and `1.005` and their negatives.
2. **Underlying type of a value with multiple states.** Suppose a product code is stored as a string and `WithVariant` extracts its regular value as an integer. `ValueType` is `string` and `BasicType` is `int`. The snapshot records the storage type's ID. When the basic type changes, update the meaning ID as well, for instance from `code/numeric` to `code/text`.
3. **Retired fields.** Keep a list for each release. A user saves order number 7 in one release. The next removes that field. A later release reuses its stable ID `N` for a quantity of 0. Without a meaning ID, the first and last definitions can appear identical, yet reopening the selection returns 0. Compare each release with its predecessor and record removed `(SchemaId, FieldId)` pairs. Flag reappearances among additions, except for migrations explicitly approved for that update. This distinguishes ID reuse from the same ID in a different schema or a stable field moving to another parent.

Test the intermediate versions during development even if a user's settings skip them. If you repurpose an ID, ask users to select the intended fields again and save a separate selection.

## Reject duplicate JSON properties

The [saved document tests](../tests/SelectionContracts/StoredDocuments.cs) reject an entire definition or selection if any single JSON object repeats a property name, regardless of values or order. For example, `"payload":"7"` and `"payload":"8"` in the same line key would leave the intended line ambiguous. Separate line keys may each have their own `payload`.

`RestoreSelection` throws `StructureSelectionRestoreException`. Its `Errors` collection contains one [document-wide error](keys.md#report-invalid-requests-together) with a null `SelectionIndex`. `StructureDefinitionSnapshot.FromJson` throws `ArgumentException`. If an earlier release read a file containing duplicates, keep the original, confirm the intended fields and values at the source and save again. If your app parses the outer JSON first, ensure its parser does not silently discard a duplicate.

The [string key tests](../tests/SelectionContracts/UnicodeKeys.cs) preserve distinct keys containing precomposed characters and combining sequences. Exporting a key with an unpaired surrogate to JSON or selection parts throws `NotSupportedException`. This prevents replacement characters from changing the key.

## Read older formats

Format 1 definitions lack list policy IDs. If the current definition sets an ID, review the difference. Checking a definition and restoring a selection answer separate questions.

| Saved selection | Behavior of the current reader, which supports format 2 |
|---|---|
| Format 1 scalar or positional `ByIndex` | Can be restored when it matches the current definition. |
| Format 1 containing `ByKey` or `All` | Rejects the entire saved selection because the original matching rules cannot be verified. Review the targets and select again. |
| Format 2 | Checks the current definition, including [matching methods and policy IDs](keys.md#restore-a-saved-selection). |

Version 0.1.0 supports only format 1 and cannot read format 2 definitions or selections. If older installations must still open the settings, preserve the originals and store migrated settings separately. When updating the package, see the [v0.2.0 upgrade and rebuild steps](compatibility.md#upgrade-from-v020).

<a id="register-calculations-again-for-recursive-parts"></a>

## Register calculations on a recursive type again

The [parts example](../tests/ExtensionScopes/Reopen.cs) uses `RepeatSelf` to define child parts and `ExtendAll` to add a cost to every part. It selects only the cost of part 3, under part 2, under root part 1. It saves the definition and selection separately. The application supplies the unit price and getter when it reopens the selection.

| Rebuilt definition | Definition comparison | Cost of the grandchild with quantity 3 after restore |
|---|---|---|
| `price/v1` at ¥100 each | Matches | ¥300 |
| `price/v2` at ¥120 each | One change to the calculation rule of `Cost` in `pricing` | ¥360 if the app accepts the new rule |

A change to the same calculation rule appears once regardless of recursion depth. Rebuilding, comparing definitions and restoring selections never compute the cost. A selection alone cannot reveal a changed unit price. Compare definitions first and manage price list and calculation versions in the app.

## Check comparison rules in recursive definitions

In the [part name tests](../tests/ExtensionScopes/RecursiveContracts.cs), the parent, child and grandchild each change their name from `a` to `A`. The case-sensitive comparison ID is `exact` and the case-insensitive one is `fold`.

| Registered rule | Changes across all names | Changes after selecting and restoring only child and grandchild names |
|---|---|---|
| `Scalar` declares `fold` | 0 | 0 |
| Declaration uses `fold`, with a `WithComparer` override of `exact` on the parent only | 1 | 0 |
| Declaration uses `exact` | 3 | 2 |

The last two definitions use the same rule at the parent. Comparing them reveals that the child's `Name` comparison ID changes from `fold` to `exact`. When the same pair of declarations occurs repeatedly, the first path reports the difference. Both definitions can restore the selection. To inspect the effective contract at a given placement, use `GetDescendants(maxDepth: 5)` and check `StructureFieldInfo.Contract`. The [dictionary key, element and extension example](../tests/ExtensionScopes/RecursiveMap.cs) also follows logical positions down to a specified depth.

The saved format remains 2. If an earlier snapshot omitted the contract at a recursive target, the ID appears to change from unspecified to specified when compared to the new definition. The saved data alone cannot identify the previous comparer. Check the declaration in the app that wrote the snapshot and compare the same inputs before updating the definition.

### Override one placement

Suppose the declaration uses `fold` for the parent, child and grandchild. Changing only the child's `Next.Name` to `exact` produces one definition change at that child. The grandchild's `Next.Next.Name` continues to use `fold`.

In the [two branches sharing one declaration](../tests/ExtensionScopes/RecursiveContracts.cs), both `A` and `B` lead to children of the same type with a `Code` field. Compare these two definitions.

| Definition | `Code` declaration | Placements and overrides |
|---|---|---|
| Before | `fold` | Parent, `A`, `B` and `B.A` use `exact` |
| After | `exact` | `A.A` and `A.B` use `fold` |

The effective rules agree at all six placements listed above. Deeper paths return to different declarations after passing those overrides. The definition diff reports two changes from `fold` to `exact`, at `B.B.Code` and `A.A.A.Code`. If only `B.B.Code` changes from `a` to `A` in the input, the earlier definition reports zero changes and the later one reports one.

<a id="when-a-shipping-fee-moves-to-a-new-parent"></a>

## When a field moves to a different group

If you know the moved fee retains its meaning, [preserve the selection with a stable ID](stable-ids.md). The following example keeps automatic IDs instead.

The [fee migration example](../tests/SelectionContracts/MovingField.cs) moves `Delivery.Fee` on an order to `Estimate.Fee` on a quote. The path-derived ID changes, so the definition diff reports one removal and one addition. Attempting to restore the old selection puts the unresolved field ID in `Errors`.

The app declares `meaningId: "delivery-fee"` and unit JPY. The migration screen looks for candidates in the new definition with the same storage type and contract. A currency change from yen to dollars or matching contracts in two groups prevents automatic selection. Even with a single candidate, confirm the move before using `GetSelection` to save a separate setting. The original setting remains usable with the original definition.

This search assumes a quote without repeated fields. If you move a repeat, check the selected elements and their matching rules as well. Meaning IDs need not be unique.

For presets stored across database tables, [rebuild the request and selector order](selection-parts.md) before restoration.
