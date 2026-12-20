# Package upgrades and compatibility

[日本語](compatibility.ja.md) · [All guides](README.md)

**Moving to the development version**　Use matching package versions and rebuild both the model and callers. Pass the complete schema to `Validate` and `BeginEdit`. SVGEN006 flags unsupported calls chained directly after [selection](selection.md). Match rows using typed `Paths` instead of diagnostic `Targets`. Timestamp keys now retain their precision in text. The saved selection format is unchanged.

For an existing app, start with [upgrading from v0.3.0](#upgrade-from-v030), [upgrading from v0.2.0](#upgrade-from-v020) and [using saved selections with an older version](#use-a-saved-selection-with-an-older-version).

| Starting point | Source and build | Settings to verify for v0.4.0 |
|---|---|---|
| v0.1 | Review [the v0.2 changes](upgrade-0.2.md), then the two rows below. Rebuild model and callers together. | Keep original files and compare representative inputs. |
| [v0.2](#upgrade-from-v020) | Change assembly references and named helpers. Regenerate and rebuild every caller. | Check nested fields and key policies. Reselect format 1 `ByKey` and `All` requests. |
| [v0.3](#upgrade-from-v030) | Align package versions and rebuild. Check repeated enum keys. | Check rule IDs, units and meaning. Delay saving individual enum keys if v0.3 readers remain. |

For every route, [compare saved definitions before restoring](restart.md), validate results on known data and save under a new name. A restored selection may now refer to a different business meaning.

## Compatibility from v1.0 onward

The first stable v1.0 release will adopt [Semantic Versioning](https://semver.org/). The table describes that policy. For v0, we mark incompatible changes with `breaking-change` and provide migration examples.

| What the guarantee covers | Examples requiring a new major version |
|---|---|
| Source and binary compatibility of public APIs in supported environments | Removing a public member, renaming a parameter used by named arguments, adding an overload that makes a valid call ambiguous |
| Generated entry points and typed selection expressions after rebuilding the model, diagnostic IDs and default severities | Breaking a valid `Order.StructureFields.Lines.ByKey(7).Price` expression, raising the severity of an existing diagnostic to an error |
| The meaning of reads and comparisons for the same definitions, rules and valid inputs | Changing key matching, equality, missing versus null, reorder detection or a documented ordering guarantee |
| Reading supported saved definitions and selections with the same contracts in a newer version | Requiring migration to read an existing selection, reinterpreting a saved key or field ID |

A backward-compatible feature, such as a selection method that leaves existing calls intact, increments the minor version. A fix that restores documented behavior, or an allocation improvement that preserves results, increments the patch version. If a fix breaks a valid existing use case, its intent alone does not qualify it for a patch release.

The guarantee excludes generated helper names and numbering, generated implementation details, diagnostic and exception wording, unspecified iteration order, whitespace and property order in JSON, and specific execution times. Rebuild models and their consumers together. Saved-format compatibility covers reading older formats. Downgrading a selection that uses new features and automatically migrating changes to application getters or matching rules are outside that guarantee.

## Upgrade from v0.3.0

Version 0.4.0 adds [JSON and XML reports](rendering.md#export-the-displayed-report-as-json-or-xml) to trees, comparisons and their displays. Existing selection and definition files keep their formats. Never pass a rendered JSON report to `RestoreSelection`.

When migrating from [v0.3.0](https://github.com/Immutive/StructuralView/releases/tag/v0.3.0), check the following before sharing settings or updating stored definitions.

- **Saved enum keys.** Both formats (JSON and [separate columns](selection-parts.md)) can store individual enum keys in format 2. Older selections remain readable. v0.3.0 cannot read the new keys. If you share settings with that version, save `All()` and check the bit in the app. Keep the old settings until every reader has been updated. Review the selection if the assembly name, type name, underlying integer type or meaning of a numeric value changes. [Delivery example](../tests/StructuralView.ViewKeys/FlagSelections.cs)
- **breaking-change — duplicate keys.** Two requests for the same field and enum key, including aliases, now fail at `Select` even when the key would be missing. Keep just one request per key.
- **breaking-change — comparison IDs.** An explicit `Equality` policy ID now appears in the effective scalar contract. `WithContract` preserves a comparison ID when you omit it. Comparing against an older definition can therefore show a new difference even when the result is unchanged. Inspect the ID and verify a known pair such as `A` and `a` before replacing the baseline. To remove a comparison ID, register the comparer again without an ID. For a [shared extension](../tests/ExtensionScopes/BulkViews.cs), do this on the added schema before `ExtendShared` or `ExtendAll`. Its contract applies to every placement. [Upgrade checks](../tests/SelectionContracts/UpdateAudit.cs)
- **Inspecting a nested definition.** When you open a reflected list element through `Group` or `Extend`, its standalone definition now uses the comparison rules of the schema that declared it. If you relied on the fallback comparison, review the [element examples](../tests/TypedPricing/TypeRules.cs) and declare the intended rule explicitly.

## Upgrade from v0.2.0

Update the model project and every project that references it to the same package version, then rebuild them together. Keep the old definition and selection until you have checked the migrated result. A successful restore can miss a change in units or a different pricing formula. Follow the [order upgrade example](../tests/SelectionContracts/UpdateAudit.cs) to check both the definition differences and actual values for known inputs. If you use v0.1.0, also read the [migration guide for v0.2.0](upgrade-0.2.md).

### breaking-change — Assembly names

The NuGet package ID and public API namespace remain `Immutive.StructuralView`. Generated helpers live in the model's namespace. The assembly names now match their respective root namespaces.

| Role | v0.2.0 | v0.3.0 |
|---|---|---|
| Runtime library | `StructuralView.dll` | `Immutive.StructuralView.dll` |
| Source generator and diagnostics | `StructuralView.Generator.dll` | `Immutive.StructuralView.Generator.dll` |

Compiled applications reference the old name. Swapping DLLs alone will leave that reference unresolved.

1. Update the model, plug-ins and app to the same package version. Update direct DLL references and any explicit loads such as `Assembly.Load("StructuralView")`.
2. Run `dotnet build -c Release -t:Rebuild` from your solution root to regenerate the code and rebuild all callers. Use an output directory free of stale DLLs.
3. Restore a saved selection and check the values, as in the [order client](../eng/compat/Program.cs). Standard saved selections require no assembly name edits. Update any assembly-qualified type names your app stores separately.

### breaking-change — Generated helper names

The list helper changed from `Rows1` to `Repeat1<TScope>` and the helper for a selected element changed from `Row1` to `Element1<TScope>`. Groups and dictionaries also gain a type parameter to distinguish where they occur in the schema. Numbers depend on the shape of the model. If your code names these types explicitly, use type inference as in the [order client](../eng/compat/Program.cs).

| Before | After |
|---|---|
| `OrderStructure.Rows1 lines = Order.StructureFields.Lines;` | `var lines = Order.StructureFields.Lines;` |
| `OrderStructure.Row1 line = lines.ByKey(7);` | `var line = lines.ByKey(7);` |

To pass a selection to another library, you can declare `StructureSelection<Order> price = lines.ByKey(7).Price;`. If a model DLL exposes generated types, replacing it alone can break code compiled against the previous return types. Rebuild callers too.

A dictionary helper `MapRowsN<TKey>` becomes `MapN<TKey, TScope>`. Generated names may have a trailing `_` to avoid a conflict. In a static extension call change the named argument `Get(row: …)` to `Get(element: …)`. The same unit price selection can be restored with matching definitions and key rules. Check the exceptions below for `Count` and tuple aliases.

### breaking-change — Nested lists and types with no readable members

If you saved an inner `Count` or `Capacity` from a generated `List<List<int>> Batches` definition, that path can no longer be restored. To select quantities, [specify the elements at each level](generated-shapes.md#nested-lists) with `Batches.All().All()` and save the selection again. If you need a count, expose it as a scalar in your app.

A generated root type that derives from a collection now triggers `SVGEN002`. Put the collection in a record member or explicitly use reflection. Declared types with no readable public members, such as `object`, can trigger the same diagnostic. Specify a concrete type, or use `StructureSchemaScalar` to compare the value as a whole. See the [inventory and price list tests](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs).

### breaking-change — Inherited members and tuples

In the [inheritance and tuple tests](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs), `CheckEffectiveMembers` reads values and matching keys from a public base declaration even when a nonpublic member hides it. If the old generated code read a different key, check that each saved selection still identifies the intended element.

For a named tuple `(int A, int B) Pair`, change `Pair.B` to `Pair.Item2` in generated field expressions. The model's tuple still exposes `B` in C#. If a saved automatic ID used the alias, keep the original selection and save a new one using the underlying field. Review comparisons and aggregates that used to count one field twice. See [supported tuple shapes](generated-shapes.md#inherited-members-and-tuples).

### breaking-change — Predicates are scoped to their list

Pass a field from the same generated list to `Where` and `WhereDisplayValue`, as in the [product code filter](selection.md#filter-by-product-code). You can keep `lines.Where(lines.Price, value => value > 10).Price`. If you deliberately shared a field declared as `StructureField<Line, int> price`, use `lines.Source.Where(price, value => value > 10).Get(price)`. The saved format for selections without predicates is unchanged.

The [valid and invalid predicate examples](../tests/StructuralView.GeneratorTests/ConditionContracts.cs) show an accidental reference to another list and an explicitly shared field. Calling `SaveSelection` on a selection that contains a predicate such as `Where` throws `NotSupportedException`. Store the kind of filter and its parameters in your app, then reconstruct the selection at startup.

### Check saved settings and comparisons

- The reader rejects [duplicate property names within one JSON object](restart.md#reject-duplicate-json-properties). Even if the old version accepted the document, decide which value to keep and remove the duplicate.
- Definition comparison now includes [comparison rules in recursive definitions](restart.md#check-comparison-rules-in-recursive-definitions). Where the old definition lacked that information, a rule difference can appear. Check the actual previous rules.
- When both sides reference the same immutable input, asking only for changes skips reading fields even after selection. A getter failure can surface later when you [read the details](design.md#evaluation-and-reuse).

### Other checks

- Supported [rectangular arrays](generated-shapes.md) no longer trigger `SVGEN002`. Diagnostic checks still cover existing valid models and unsupported types.
- Keyed `Repeat`, `RepeatSelf` and `RepeatReference` now accept an optional final `keyLabel` callback. Use it to give a key a heading even when the key is excluded as a field, as in the [display and translation example](display-defaults.md#check-for-missing-translations-and-handle-fallback). Rebuild direct calls as written. For code that converted a method group to a delegate, call the method from a lambda.
- [Stable IDs](stable-ids.md) are optional. When replacing an automatic ID with a different one, check how to migrate the selection. [Selections in database columns](selection-parts.md) and JSON use the same matching rules.
- The constraint on `RepeatValues<TCollection, TElement>` has widened from `IReadOnlyList<TElement>?` to `IReadOnlyCollection<TElement>?`. Existing lists and arrays still work.
- On a positional record, `[field: StructureSchemaKey]` applies to the private backing field. The generator reports the informational diagnostic `SVGEN004`. To use the public property as a key, change the target to `[property: StructureSchemaKey]` and check matching rules and saved selections.
- A failed restore raises `StructureSelectionRestoreException`, a subclass of `ArgumentException`. Existing `catch (ArgumentException)` handlers still work. Revisit tests that require an exact exception type. Handle all entries in `Errors` together as in the [settings screen example](../tests/SelectionContracts/SelectionScreen.cs). `SelectionIndex` is the zero-based position of a saved request. It is null for a document-wide error. Restore never returns a partial selection.

## Use a saved selection with an older version

Even format 2 requires matching definitions and rules at the destination. The [consumer test](../eng/compat/Program.cs) selects the price of line 7 and restores the result in both directions between v0.2.0 and the candidate. The key still identifies that price after the lines change order.

If the candidate saves the price and a new `DoublePrice` field together, the older definition rejects the entire selection because it lacks the new field, even with the same order schema ID. Keep the original settings. Save a separate selection of fields supported by the older version, for example `schema.Select(lines.ByKey(7).Price).SaveSelection()`. When changing matching rules, also check the [restore requirements](keys.md#restore-a-saved-selection).

## Test compatibility using the package

[Standard verification](verification.md) builds a consumer against the current package and checks differences from the [v0.2.0 baseline](../eng/compat/0.2.0). To check only a candidate, run these commands from the repository root.

```sh
dotnet pack src/StructuralView -c Release -o artifacts/compat
python3 eng/compat.py artifacts/compat/Immutive.StructuralView.*.nupkg
```

Keep just one candidate in the output directory. To repeat the [Linux CI checks](../.github/workflows/verify.yml), place the [v0.2.0](https://github.com/Immutive/StructuralView/releases/tag/v0.2.0), [v0.3.0](https://github.com/Immutive/StructuralView/releases/tag/v0.3.0), and [v0.4.0](https://github.com/Immutive/StructuralView/releases/tag/v0.4.0) release packages in `artifacts/baseline`. [Check all three SHA-256 digests](distribution.md#check-a-downloaded-file) before running the generators and client code. Each option can run independently.

```sh
python3 eng/compat.py artifacts/compat/Immutive.StructuralView.*.nupkg \
  --baseline artifacts/baseline/Immutive.StructuralView.0.2.0.nupkg \
  --binary-baseline artifacts/baseline/Immutive.StructuralView.0.3.0.nupkg \
  --report-baseline artifacts/baseline/Immutive.StructuralView.0.4.0.nupkg
```

`--baseline` checks the recorded baseline against the actual old package, verifies restore in both directions and checks rejection and reselection when downgrading a new field. The v0.2.0 client binary cannot resolve its previous assembly reference with only the new DLL available. Rebuilding the same client source against the candidate restores the price of line 7 from the saved selection.

`--binary-baseline` builds the [order client](../eng/compat/Program.cs) once per target (.NET 10 and .NET 11) against v0.3.0. It keeps the client and generated model unchanged and replaces only `Immutive.StructuralView.dll`. Each process checks the loaded DLL against the SHA-256 digest of the DLL in the corresponding package. Each version restores the typed selection `lines.ByKey(7).Price` saved by the other. The check verifies key 7 and the price change from 100 to 50 after reordering. Both versions can restore a selection of all flags from v0.3.0. The candidate can restore a single bit it saved and v0.3.0 rejects that selection at index 0. Other combinations of a regenerated model DLL and an old client require separate checks.

`--report-baseline` repeats the DLL swap with an application built against v0.4.0. The app saves a single flag with each DLL and restores it with the other. The JSON and XML reports must agree on the change from 100 to 50, and the string and `TextWriter` overloads must agree within each format.

### Read the differences

The [compatibility script](../eng/compat.py) uses a separate temporary directory for each package and restores the specified version from a single local feed. Roslyn from a stable .NET 10 SDK reads [DLL declarations and diagnostics](../eng/compat/Contracts.cs). Public declarations and generated results use a consistent order. A minus sign marks a removed baseline line and a plus sign marks an addition.

| Check | What it covers |
|---|---|
| [Public API](../eng/compat/api.diff) | Public and nested types, public and protected members, base types, interfaces, parameter names, types and defaults, return types, nullability, generic constraints, property accessors, enum values and selected attributes |
| [Generated results](../eng/compat/generated.diff) | Order entry points, index and key selection, generated helpers. A candidate-only nested inventory model includes a dictionary value with its own `Key` field and a set |
| [Diagnostics](../eng/compat/diagnostics.diff) | Diagnostic IDs and severities for a generic root, rectangular arrays, duplicate keys and attributes on private fields |
| [Consumer execution](../eng/compat/Program.cs) | Prices after reordering, missing versus null, display defaults, generated and runtime selections, saving and restoring the same field placement after extending a type or a shared definition |

Even additions fail the check if they differ from the recorded changes. A signature change appears as a removal and an addition. A relaxed constraint may preserve all existing calls, while an extra overload can make a call ambiguous. Verify the impact in the relevant usage examples.

For an intentional change, prepare a migration example and the corresponding tests. Run the command above with `--update` to refresh the differences while preserving the baseline files. Review each change with `git diff -- eng/compat` and repeat the check without `--update`.

The script cannot assess diagnostic wording, generated source whitespace or internals, every attribute, or the meaning of arbitrary models and comparers. Use the [runtime checks](verification.md) for value, order, display and persistence behavior.

When a field has moved, [inspect the old and new parent IDs](stable-ids.md) before accepting the migration.
