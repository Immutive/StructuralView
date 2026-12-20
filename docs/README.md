# StructuralView guides

**Define once. View anywhere.**

[日本語](README.ja.md) · [Website](https://immutive.github.io/StructuralView/) · [Online guides](https://immutive.github.io/StructuralView/docs/)

- [Quick start · v0.4.0](quick-start.md)
- [Validate an existing model · preview](editing.md#validate-an-existing-model)
- [Edit and validate a draft · preview](editing.md)

Look up an API · [Core](public-types.md) · [Validation, editing and UI](editing.md#choose-a-package)

Use **v0.4.0** for [comparing orders](https://immutive.github.io/StructuralView/playground/) and reports. Try draft editing and validation in the [development Playground](https://immutive.github.io/StructuralView/playground/?edit=draft). [Install the package](overview.md#install-the-published-version) · [Upgrade from v0.3.0](compatibility.md#upgrade-from-v030) · [Previous guides](https://github.com/Immutive/StructuralView/blob/v0.3.0/docs/README.md)

<a id="how-far-do-i-need-to-go"></a>

## Produce reports in two languages from one comparison

New here? Start with [a running app](quick-start.md), see [how one input supports multiple views](concepts.md), then [pick a definition for your model](schema-sources.md). Stop after the first page if the generated schema fits.

[Download the example](https://immutive.github.io/StructuralView/assets/FirstView.zip), extract it and run `dotnet run`.

1. [Declare the model with attributes](quick-start.md#declare-the-model-and-compare-two-snapshots). Compare the entire schema once.
2. [Translate field names](quick-start.md#name-fields-with-resources). Supply English and Japanese labels in .resx files.
3. [Check the output](quick-start.md#check-the-output). Show the current settings and the changes in each language.

## Find a task

- **Changes** · [Match items after a reorder](keys.md) → [choose the comparison scope](selection.md).
- **Reports** · [Set labels and language](display-defaults.md) → [export a table](rendering.md).
- **Saved settings** · [Restore a preset](restart.md) → [handle a changed definition](stable-ids.md).
- **Existing classes** · [Use an unannotated type](views.md#use-a-model-without-attributes) → [customize its rules](type-rules.md).

| Goal | Start here |
|---|---|
| Assess the fit | [Constraints and rollout](adoption.md) · [Other implementations](../benchmarks/Competitors/README.md) |
| Define a schema | [Attributes, reflection or code](schema-sources.md) · [Choose and extend fields](first-schema.md) · [Fields and values](views.md) · [Nested data](generated-shapes.md) · [Type rules](type-rules.md) |
| Add a calculation | [One branch](extensions.md) · [Several collections](bulk-pricing.md) · [Reuse a value](../examples/ViewComposition/PricedLine.cs) |
| Follow an element | [Track elements by ID](package-usage.md) · [Key or position?](keys.md) · [Array indices](sequences.md) |
| Choose what to compare | [Select fields](selection.md) · [Filter elements](filters.md) |
| Change only the display | [Explore different views](concepts.md) · [Hide a change](display.md) · [Translations](display-defaults.md) · [Element labels](collection-display.md) |
| Build a report | [Layouts and formats](rendering.md) · [Code and results](overview.md) |
| Restore saved settings | [After restart](restart.md) · [Database columns](selection-parts.md) · [Stable IDs](stable-ids.md) |
| Find working code | [Interactive examples](use-cases.md) · [Complete workflows](workflows.md) |

<a id="four-choices-to-make-first"></a>

## Separate the data from its views

Suppose a screen should show fewer fields while the audit log keeps every change. Both can use the same stored model.

1. The application supplies [immutable, acyclic snapshots](../tests/ChangeReuse/ImmutableInputs.cs) before and after a change.
2. A [schema](design.md) defines a tree of available fields and the rules for matching elements.
3. Call `Compare` for changes. Optionally [select fields](order-view.svg) first to narrow the comparison. Use [`Read`](tree.md) for current values.
4. Log the comparison and [use `ForDisplay` to show selected changes](display.md) on screen. You can change the display without running the comparison again.

## Troubleshooting

- **No generated fields?** Check the [model project](../skills/structuralview/SKILL.md), C# 14 and [generator diagnostics](../src/StructuralView.Generator/README.md).
- **A change is missing?** Check for [mutated input](design.md), a [missing value](../examples/OrderReview/Adjustments.cs) or a [price error](price-recovery.md).
- **A saved selection fails?** Keep the original and [check the failed request](../examples/OrderReview/SavedScreens.cs).
- **Upgrading?** [From v0.2.0 or v0.3.0](compatibility.md) · [From v0.1.0](upgrade-0.2.md)

## Run the repository examples

<details>
<summary>Source files and commands for .NET 10 and 11</summary>

Run from the directory containing [global.json](../global.json) with both SDKs installed. The first command overwrites matching files in `artifacts/example`. You can also target `net11.0`.

- [OrderReview](../examples/OrderReview/Program.cs) · [Inputs](../tests/OrderExample/Order.cs) · [Layouts](../examples/OrderReview/OrderLayouts.cs) · [Tables](../examples/OrderReview/tables.md)
- [OrderTree](../examples/OrderTree/Program.cs) · [Expected tree](../examples/OrderTree/order.txt)
- [ViewComposition](../examples/ViewComposition/Program.cs)

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0 -- artifacts/example
dotnet run --project examples/OrderTree -c Release -f net10.0
dotnet run --project examples/ViewComposition -c Release -f net10.0
```

</details>

## Evidence and limitations

[Checks and Native AOT](verification.md) · [Package](distribution.md) · [Combinations](combination-tests.md) · [Display order](quality.md) · [Limits](assurance.md) · [Benchmarks](../benchmarks/README.md)
