# Use cases and regression tests

[日本語](use-cases.ja.md) · [All guides](README.md)

You can also browse by [public type](public-types.md). To reproduce the diagrams, set the price to 50 in case 48 for [matching lines](keys.md) and case 49 for [hiding a change](display.md).

See [which examples support your goals](design.md#business-problems-and-adoption-goals) and [what the application handles](design.md#library-and-application-responsibilities).

## Run an example

On the site, click any number in the table to run its C# in the Playground. In [example 17](https://immutive.github.io/StructuralView/playground/?case=17), set the price to 25. Line 7 changes to 25 and the two missing lines stay missing. Read the [source](../site/Scenarios/Case17.cs) or run the same code at the repository root.

```sh
dotnet run --project site/RunExamples -c Release -f net10.0 -- 17 25
```

The first argument selects an example. The second sets the input between 1 and 99. Each example isolates one decision. The last column links to the broader regression checks, including reflection, diagnostics and package installation where applicable. [Try several operations together](workflows.md)

If you are new to StructuralView, start with the [package-only order example](package-usage.md). Use the table below to find models and executable checks for a specific behavior.

For example, [`CheckRequestedRows`](../tests/SelectionContracts/Program.cs) in case 17 requests unit prices for line IDs 10, 7 and 9 in that order. Of these three lines, the original order contains only line 7, so the results are missing, 100 and missing. Run this command from the repository root to execute the entire project, including case 17.

```sh
dotnet run --project tests/SelectionContracts -c Release -f net10.0
```

For .NET 11, specify `-f net11.0`. For the other C# examples, substitute the project containing the linked file. The Python script in case 39 follows the [separate model and application project instructions](../skills/structuralview/SKILL.md) using the package. See the [full verification steps](verification.md).

## Troubleshooting

- **Several missing prices have the same path.** In case 17, the paths for lines 10 and 9 both end at `Lines`. See how [`CheckOrigins`](../tests/SelectionContracts/SelectionScreen.cs) uses `SelectionIndex` to identify the request behind a result. It also works when one request such as `All()` yields multiple values.
- **A saved selection fails to load.** In case 25, [`FindProblems`](../tests/SelectionContracts/SelectionScreen.cs) cross-references restoration errors with [changes in the definition](restart.md) before reading any input. It reports problems with the first, third and fourth settings out of four, in the original order.

## Use cases

Start with the decision you need to make. In example 49 a discount reviewer checks the unit price, while an auditor also tracks shipping. Open the number for the example, the API name for instructions or the last column for tests. Look for the same example number in the [design guide](design.md) to see the reasoning. Test inputs can differ from Playground inputs.

| No. | Goal | Expected behavior and API guide | Regression test |
|---|---|---|---|
| 01 | Read stock and delivery options from one model | Compare generated and reflection-based schemas for rectangular arrays, flags and mutually recursive types. · [`ByCoordinate`](generated-shapes.md#rectangular-arrays) | [Program](../tests/StructuralView.GeneratorTests/Program.cs) |
| 02 | Track stock by lot without changing the supplier’s types | Declare which members to include and how to treat elements without changing the model type. · [`Define`](schema-sources.md#choose-an-approach-for-your-model) | [TypeRules](../tests/TypedPricing/TypeRules.cs) |
| 03 | Skip saving when the quantity is unchanged | `HasChanges` agrees with the presence of changes. · [`HasChanges`](selection.md#read-the-results) | [CheckCaching](../tests/SelectionContracts/Program.cs) |
| 04 | Stop counting after the requested number of boxes | Both `VisitValues` and `VisitChanges` support early termination. · [`VisitChanges`](selection.md#process-changes-in-a-single-pass) | [ArrayVisits](../tests/SelectionContracts/ArrayVisits.cs) |
| 05 | Audit several discounts against the same original price | Compare two trees from `Read` on the same schema, reusing values and failures. Reject trees read with a different schema and trees taken from either side of a comparison. · [`CompareTrees`](selection.md#compare-with-a-previous-read) | [TreeReuse](../tests/ChangeReuse/TreeReuse.cs) |
| 06 | Report a price change as a whole or by component | Use attributes to treat a member as a scalar or explore its structure. · [`StructureSchemaScalar`](type-rules.md#defaults-by-declared-type-and-overrides-by-member) | [Program](../tests/StructuralView.GeneratorTests/Program.cs) |
| 07 | Enforce case sensitivity for seal codes alone | Overriding a type default for one field leaves other fields unaffected. · [`WithComparer`](views.md#use-a-model-without-attributes) | [TypeRules](../tests/TypedPricing/TypeRules.cs) |
| 08 | Check price, quantity and subtotal for a specific line | Use `Values` on the result of `Read` to retrieve the selected values. · [`Read`](selection.md#read-the-results) | [CheckOrders](../tests/SelectionContracts/Program.cs) |
| 09 | Trace a moved line to its original position after filtering | Distinguish original positions from the order before and after sorting. · [`GetCounterpart`](display.md#build-a-custom-view) | [TreeNavigation](../tests/ChangeReuse/TreeNavigation.cs) |
| 10 | Find the same shelf despite a difference in key casing | Construct a relative path and use it to look up a subtree. · [`RelativeTo`](tree.md#find-a-value-starting-at-one-element) | [TreeNavigation](../tests/ChangeReuse/TreeNavigation.cs) |
| 11 | Identify the original line from a translated view | Recover the comparison key and original location after changing the displayed identifier. · [`GetSourcePath`](collection-display.md) | [CollectionDisplay](../tests/DisplayContracts/CollectionDisplay.cs) |
| 12 | Keep saved columns when shipping moves | Retrieve a field by its stable ID and reject duplicates. · [`WithFieldId`](stable-ids.md#save-and-restore-a-selection) | [StableIds](../tests/SelectionContracts/StableIds.cs) |
| 13 | Add fees only to the intended addresses | Distinguish the declared type, a shared schema and one particular placement of that schema. · [`ExtendShared`](bulk-pricing.md) | [Program](../tests/ExtensionScopes/Program.cs) |
| 14 | Keep charges for parts and labor with the same ID distinct | Convert separately at different placements even for the same key. Computed fields at the same placement share a conversion. · [`ExtendAll`](extensions.md#add-scalars-in-bulk) | [BulkPricing](../tests/ExtensionScopes/BulkPricing.cs) |
| 15 | Calculate amounts only for selected lines | Attach calculations to the root and to lines, skipping those outside the selection. · [`Extend`](extensions.md#what-each-get-selects) | [Program](../tests/TypedPricing/Program.cs) |
| 16 | Get the same subtotal from a field picker and from code | Find and select fields after composing schemas, then compare the results with a typed selection. · [`GetSelection`](selection.md#let-users-choose-fields-at-runtime) | [TypedViews](../tests/TypedPricing/TypedViews.cs) |
| 17 | Keep prices in request order even when lines are missing | Use `Select` to request unit prices by key. Return values in request order, including missing entries. · [`ByKey`](keys.md#map-results-back-to-screen-rows) | [CheckRequestedRows](../tests/SelectionContracts/Program.cs) |
| 18 | Search by exact price or by the rounded display | Distinguish a filter on raw values from one on formatted strings. · [`WhereDisplayValue`](display.md#find-elements-by-display-text) | [PriceRecovery](../tests/TypedPricing/PriceRecovery.cs) |
| 19 | Reopen a saved shelf and its grid location | Restore dictionary keys, dictionary values and rectangular array coordinates distinctly. · [`ByCoordinate`](keys.md#select-a-rectangular-array-cell-by-coordinate) | [MapAndCoordinate](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs) |
| 20 | Distinguish an unset quantity from an absent line | Distinguish a null value, a null ancestor and a missing element. · [`StructureValueStatus`](tree.md#print-each-node) | [CheckStates](../tests/SelectionContracts/Program.cs) |
| 21 | Distinguish amounts from identical placeholder text | Preserve the original value while handling numbers, substitute text, unavailable data and errors. · [`WithVariant`](type-rules.md#preserve-a-custom-state-type-through-comparison-and-display) | [StatefulPrices](../tests/TypedPricing/StatefulPrices.cs) |
| 22 | Review only products that recovered from import errors | Even when two labels look identical, select only products that went from an import error to a regular value. · [`WhereDisplayValue`](price-recovery.md#search-by-text-and-check-the-direction-of-a-change) | [PriceRecovery](../tests/TypedPricing/PriceRecovery.cs) |
| 23 | Reuse saved columns and detect removed fields | Preserve order and keys and detect mismatches. · [`SaveSelection`](keys.md#restore-a-saved-selection) | [Program](../tests/SelectionContracts/Program.cs) |
| 24 | Restore box selections from a database and detect rule changes | Decompose nested element selectors and reconstruct them after checking order, matching rules and keys. · [`ExportSelection`](selection-parts.md#choose-the-columns-to-store) | [SelectionParts](../tests/SelectionContracts/SelectionParts.cs) |
| 25 | Show every saved selection that needs repair | Associate problems with the original positions in the saved settings. · [`RestoreSelection`](keys.md#report-invalid-requests-together) | [SelectionScreen](../tests/SelectionContracts/SelectionScreen.cs) |
| 26 | Track the same shipping field from quote to invoice | Recognize a moved field as a change to the same ID instead of separate removal and addition events. · [`ExportStructure`](restart.md#respond-to-schema-changes-in-an-app-update) | [StableIds](../tests/SelectionContracts/StableIds.cs) |
| 27 | Recalculate the same component after a rate change | Register the rules again, detect revisions and carry selections forward. · [`ExtendAll`](restart.md#register-calculations-on-a-recursive-type-again) | [Reopen](../tests/ExtensionScopes/Reopen.cs) |
| 28 | Show shipping internally and omit it from the quote | Check model defaults against screen-specific settings. · [`WithMember`](display-defaults.md#change-display-hierarchy-and-order) | [DisplayDefaults](../tests/DisplayContracts/DisplayDefaults.cs) |
| 29 | Follow a shipping change across different display hierarchies | Preserve the comparison when using different styles on each side. · [`GetCounterpart`](display.md#change-the-order-or-hierarchy-on-one-side) | [DisplayTree](../tests/DisplayContracts/DisplayTree.cs) |
| 30 | Avoid counting each field of an added line as a change | Trace its display location to the original value, direct change and related changes. · [`GetSourceNode`](selection.md#trace-a-change-or-display-node-back-to-a-field) | [DisplayTree](../tests/DisplayContracts/DisplayTree.cs) |
| 31 | Count changes even when only one side is visible | Match the two sides even when one is hidden. · [`GetCounterpart`](display.md#inspect-individual-changes) | [DisplayTree](../tests/DisplayContracts/DisplayTree.cs) |
| 32 | Preserve change decisions across languages and formats | Present previously compared values in multiple languages and number formats. · [`ForDisplay`](display.md#language-and-number-formats) | [Program](../tests/DisplayContracts/Program.cs) |
| 33 | Find missing translations before opening a view | Detect missing translations before reading the input. · [`GetMissingTranslations`](display-defaults.md#check-for-missing-translations-and-handle-fallback) | [DisplayDefaults](../tests/DisplayContracts/DisplayDefaults.cs) |
| 34 | Show different precisions without fetching prices again | Display the same result again without reading values a second time. · [`ForDisplay`](rendering.md#reuse-a-display) | [DisplayTree](../tests/DisplayContracts/DisplayTree.cs) |
| 35 | Keep written reports consistent with in-memory output | Compare Markdown, HTML, JSON and XML strings with the corresponding writer output. · [`WriteJson`](rendering.md#export-the-displayed-report-as-json-or-xml) | [Program](../tests/RenderContracts/Program.cs) |
| 36 | Use the same changes for summary and detailed reports | Reuse the displayed content while changing order or expansion depth. · [`RenderMarkdown`](rendering.md#compare-long-and-wide-tables) | [ComparisonLayout](../tests/RenderContracts/ComparisonLayout.cs) |
| 37 | Explain a price change hidden by rounding | Check headings and notes against the display language and changes. · [`WithPath`](rendering.md#translate-table-headings-and-notes) | [ComparisonLayout](../tests/RenderContracts/ComparisonLayout.cs) |
| 38 | Stop after the first array change | Preserve the order of values and changes in a full traversal and when stopping early. · [`VisitValues`](selection.md#process-changes-in-a-single-pass) | [ArrayVisits](../tests/SelectionContracts/ArrayVisits.cs) |
| 39 | Track a reordered line from a separate project | Build the model and consumer separately from the actual package, then run the application. · [`ByKey`](../skills/structuralview/SKILL.md) | [verify_usage](../eng/verify_usage.py) |
| 40 | Revise shipping without changing the original order or billing address | Share one address between two locations and read the original values after a revision that reuses part of the data. · [`CompareTrees`](design.md#immutable-inputs) | [ImmutableInputs](../tests/ChangeReuse/ImmutableInputs.cs) |
| 41 | Choose box fields before data arrives and read quantities later | Distinguish definitions from actual elements in nested collections. Follow fields and ancestors before supplying input. · [`GetDescendants`](views.md#navigate-nested-collections) | [CheckLogicalTree](../tests/SelectionContracts/Program.cs) |
| 42 | Compare prices across changes in key casing | Verify direct comparison, comparison of existing trees, reversed sides and notifications at every stopping point. · [`WithKey`](keys.md#match-codes-with-different-spellings) | [ComparisonOrder](../tests/SelectionContracts/ComparisonOrder.cs) |
| 43 | Check whether a reorder is visible after hiding lines | Determine priority order and visibility from the lines visible on each side. · [`ForDisplay`](display.md#build-a-custom-view) | [DisplayOrder](../tests/DisplayContracts/DisplayOrder.cs) |
| 44 | Match changed prices to product keys in an HTML table | Check headings, cells and changed rows for different dictionary displays and table layouts. · [`RenderHtml`](rendering.md#render-markdown-and-html-from-one-comparison) | [TableContent](../tests/RenderContracts/TableContent.cs) |
| 45 | Tell a hidden cell from a missing value | Distinguish an omitted projection, a hidden field, a missing value, null and an empty string. · [`RenderMarkdown`](display.md#when-a-wide-table-has-empty-cells) | [TableContent](../tests/RenderContracts/TableContent.cs) |
| 46 | Restore tracking when multiple delivery options apply | Distinguish ordinary enums from sets of flags. Check sign bits, combinations, aliases, unnamed values and persistence. · [`All`](generated-shapes.md#detect-changes-to-individual-flags) | [FlagSelections](../tests/StructuralView.ViewKeys/FlagSelections.cs) |
| 47 | Track repeated weighings of one product by line | Switch from product IDs to line IDs. Track state changes with identical labels and follow the next weighing. · [`RestoreSelection`](restart.md#audit-rules-and-field-ids-during-upgrades) | [OrderWeights](../tests/SelectionContracts/OrderWeights.cs) |
| 48 | Distinguish the original line from the first line after sorting | After reordering, ID 7 still identifies line 7. The first line is now 8. Check the IDs even when the prices match. · [`ByIndex`](keys.md#choose-how-to-match-elements) | [GuideChoices](../tests/DisplayContracts/GuideChoices.cs) |
| 49 | Review the discount alone and retain shipping changes for audit | Selecting just the price gives one change. Hiding shipping after comparison leaves two changes, one hidden. · [`ForDisplay`](display.md#exclude-a-field-from-comparison-or-hide-it-on-screen) | [GuideChoices](../tests/DisplayContracts/GuideChoices.cs) |
| 50 | Check an immutable time window | Start 7 is valid. Start 33 violates the rule on both endpoints when the end is 20. · [`Validate`](design.md#validate-a-time-window) | [Validation](../tests/ValidationContracts/Program.cs) |

## Scope

Cases 01–39 follow the [original inventory](https://github.com/Immutive/StructuralView/issues/87). Cases 40–41 cover [design assumptions](design.md), 42–45 combine comparison, display and output, and 46–47 cover enums and settings migration. Cases 48–49 reproduce the guide diagrams.

- For rectangular arrays, flags and mutually recursive types, see the [models and selections compiled by the generator tests](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs).
- When the types or units differ, the application supplies the conversion, as shown in the [common order schema](../tests/ChangeReuse/CommonOrder.cs). A field name alone cannot determine how to convert a value.
- The application registers calculations and predicates. Saved data includes selections and the information needed to check the definition. See [reopening a saved view](restart.md).
- Where generated, handwritten and reflection-based schemas support the same operation, the tests compare values, differences, saved data and restoration on the same inputs. The cases cover specific inputs and make no general performance guarantees. See [combination tests](combination-tests.md) and [benchmarks](../benchmarks/README.md).

To combine several operations in one application, [open a complete workflow](workflows.md).

[Editing an immutable shipment](design.md) uses a separate model assembly. EditingContracts verifies programmatic updates, cancellation and persistence.

[Edit a filtered table](design.md) in the Playground. Paste 8 and 2 into the first product to see both cells stay unchanged. Retry with 7 and 2 to update the detail and total together.

Enter 1e- in a parcel price in the [generated shipment editor](design.md). Switch languages, layout and input components, then follow the error to the original field without losing the incomplete input.

The [Windows Playground](../examples/DesktopPlayground/Program.cs) changes the shipment price from 5 to 12 in WinForms and reverts it to 5 in WPF. Set it to 9 programmatically and save. The next reset restores 9. Run this on Windows. Append ` -- --check` for the automated check.

```shell
dotnet run --project examples/DesktopPlayground -c Release
```

In the same example, select two rows of prices and quantities. Paste 12 and 3, then 8 and 4 as one rectangle in WPF. The first total in WinForms becomes 36. Replacing the last 4 with x rejects the entire paste. [Edit a rectangle in a Windows grid](design.md#edit-a-rectangle-in-a-windows-grid)

Open Tokyo · HQ in the [address column](design.md#open-details-from-a-group-column) and change the floor from 2 to 4. One change appears even though the city and site stay the same. Move order 7 to the end. The open address still belongs to order 7.

[Share the query](design.md#share-a-row-query-across-views) across pages. Sort by descending price and paste 5 and 30 into orders 8 and 7. Order 7 moves to the top and the total becomes 40.

In the [10,000 parcels example](../site/Playground/GeneratedEditorDemo.razor), choose “Prices from 5001, highest first” and paste 31 and 42 into the first two prices. Both rows leave the table. Add one unit to tracked parcel 10000 and its subtotal becomes 62. Read-only mode blocks editing in both views and prevents saving. Unlock the shipment, review three changes and download the report. After a simulated failure, turn off the simulation and retry. Resetting a subsequent edit restores the subtotal of 62. This example saves in page memory.
