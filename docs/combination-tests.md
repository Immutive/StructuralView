# Test selection, comparison and display together

[日本語](combination-tests.ja.md) · [All guides](README.md)

The [exhaustive test for small inputs](../tests/SelectionContracts/CombinationCases.cs) computes expected results directly from the input and checks generated, handwritten and reflection-based schemas separately. For example, when a product's amount drops from 1 to 0, a search for amount 1 excludes the product if you read the revised list alone. The comparison still reports a change to that product's amount because the original value matched.

The first check covers every pair in a small domain, 26 × 26 = 676. A passing run establishes agreement on those inputs. Add examples for your own keys, duplicate policy, null states and collections large enough to exercise your code. [Use the same input contract](design.md) when building the expected answer.

## Scope of the exhaustive test

Product IDs are 1 and 2, with no duplicates. Each amount is null, 0 or 1. There is one null list, one empty list, six single-product lists and 18 two-product lists including both possible orders. Using each of these 26 inputs on both sides gives 676 pairs, including identical inputs.

| Selection | How the test computes the expected result |
|---|---|
| All products | Keep every product in input order. |
| ID 1 | If missing, return one result with status `Missing`. |
| ID 2, then 1 | Return values in request order. Keep input order in the tree and display. |
| Amount 1 | Keep products whose amount is 1 on either side. |
| Display text “00” | With a two-digit integer format, keep products whose amount is 0 on either side. |

A null list produces `NullAncestor` at the parent for every selection. An absent ID gives `Missing`. If the product exists and its amount is null, the result is `Present`. `SelectionIndex` distinguishes requests even when several missing values share the same parent path.

Check value status and change count independently. When a null list becomes an empty list, there are no product additions but one `Modified` change at the list itself. Two empty lists produce no changes.

The 676 pairs and five selections give **3,380 cases** per way of defining a schema. Each case checks `Compare` and `CompareTrees`. The test matches IDs in the input to predict additions, removals and amount changes. It compares the relative order of surviving products to predict reorders. Addition and removal indices refer to positions before filtering. The same tree participates in comparisons with different inputs. Its standalone results must remain unchanged throughout.

- For selections that can be saved, the test compares the saved form of a generated typed selection with that of a dynamic selection built from the schema. It restores the selection with each schema. The two function-based filters are rebuilt each time.
- The comparison display uses two digits on the left and three on the right. The test checks original values and positions, matches across sides, display order and lookups of field definitions from changes and displayed items.
- The [shared calculation test](../tests/SelectionContracts/CombinationLifetime.cs) makes 24 concurrent requests against an input whose conversion fails. Reading values, displaying the tree and comparing it must all yield the same exception instance. Calling `Read` again on that input retries the conversion. During a new comparison with valid inputs, two fields share the conversion result for each input.

## Equivalent keys, reverse comparisons and early termination

The [price and product code test](../tests/SelectionContracts/ComparisonOrder.cs) compares all 16 ordered subsets of a, b and c with all 16 ordered subsets of A, B and C. Keys match without regard to case, while codes compared as values retain their spelling. Prices by position are 0, 1 and null before the change and 1, 2 and null after it.

The test covers the whole input, all prices, the price for key A and prices filtered to 1. Running each selection against generated, handwritten and reflection-based schemas gives 3,072 cases per runtime. Expected change order, values, paths and relative order of surviving keys come from the input. The test checks direct comparisons, comparisons of previously read trees and comparisons in reverse. It verifies both `StructurePath` and the actual spelling of the key on each side. It calls `VisitChanges` 9,930 times, covering every possible stopping point as well as uninterrupted completion.

## Reorder visibility and rendered tables

The [display order tests](../tests/DisplayContracts/DisplayTree.cs) and [visibility checks](../tests/DisplayContracts/DisplayOrder.cs) combine ordered subsets of three lines on both sides. Whichever side has priority, lines unique to the other side must appear in the expected position. For each of the five ways to reorder all three lines, each side has eight subsets of visible lines. The test checks both the full display and the changes-only display. Each schema construction method covers 512 order cases and 640 visibility cases.

For example, reorder 1, 2, 3 to 1, 3, 2. Hiding 1 on the left still reveals that 2 and 3 switched places, but only part of the list is visible on both sides. The change is `PartiallyVisible`. Hiding 2 on both sides preserves the visible order of 1 and 3, so the reorder is `Hidden`. In either case the original comparison contains one reorder.

- [Repeated display and output](../tests/DisplayContracts/DisplayReevaluation.cs) checks that selecting by key or value avoids rereading the list when redisplaying or exporting. It also checks that the display language can be switched back for fields on inherited and generic types.
- [HTML checks](../tests/RenderContracts/TableContent.cs) cover 224 combinations of generated and reflection-based schemas, dictionary displays on each side, seven layouts, inline or separate values and the preferred side. The test parses the fragments as XML and checks column counts, header `scope`, line breaks, special characters, changed rows and the values on both sides. It also checks Markdown and HTML cells when [an amount is hidden on one or both sides](display.md#when-a-wide-table-has-empty-cells).

## Two branches returning to a shared declaration

The [recursive comparison test](../tests/ExtensionScopes/ContractMatrix.cs) compares a part's `Code` with or without case sensitivity. It independently selects the effective rule for eight locations, comprising the parent, two children, four grandchildren and the declaration used farther down. Only locations that differ from the declaration need overrides.

The test saves all 256 definitions as JSON, restores them and checks **65,536 pairs** of old and new definitions. It derives the expected changes directly from the eight rules in each definition. It checks that unchanged locations stay out of the result, that all changes to overrides and shared declarations are present and that each comparison ID is correct on both sides. When several paths reach the same pair of declarations, the first path represents them. See [how to compare rules in recursive schemas](restart.md#check-comparison-rules-in-recursive-definitions).

## Related checks

| Area | Executable checks |
|---|---|
| Shared definitions, recursion, calculated fields, reentrancy, duplicate keys and exceptions | [Where extensions apply](../tests/ExtensionScopes/Program.cs), [concurrent reads](../tests/ExtensionScopes/ScopeRegressions.cs), [distinct input conversions](../tests/TypedPricing/TypedViews.cs) |
| Regular and ordered dictionaries, sets and value comparison rules | [Order of surviving keys, alternative implementations and key-only selection](../tests/ChangeReuse/CollectionSemantics.cs) |
| Type limits, nulls, empty strings, infinities and undefined enum values | [Paths, declared types and values for 55 fields checked against the model after restoring selections and during visits](../tests/ChangeReuse/ScalarLimits.cs) |
| Minimum and maximum 32-bit integers, adjacent and widely spaced keys | [Addition and removal positions, reordering and saved-key lookups](../tests/ChangeReuse/SparseKeys.cs), [gaps, duplicates, custom matching and concurrent first lookup](../tests/StructuralView.EngineRegression/IntegerKeys.cs) |
| Identical references and input lifetime when only one side is retained | [With and without filters, before, during and after change enumeration, including shared values and exceptions](../tests/ChangeReuse/SnapshotSharing.cs) |
| Input enumerators, concurrent access to distant elements and unloadable types | [Disposal on failure, avoiding reads of unselected values and collection of types after comparison and rendering](../tests/ChangeReuse/EvaluationLifetime.cs) |
| Internal lists used for lazy evaluation | [Positions at a logical length of `int.MaxValue`, reentrancy, shared values and exceptions, and release of the getter after all elements have been evaluated](../tests/StructuralView.EngineRegression/DeferredStorage.cs) |
| Dictionary and set matching, selecting keys alone, multidimensional arrays and positional matching | [Actual keys and comparers](../tests/StructuralView.ViewKeys/CollectionKeys.cs), [keys and coordinates](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs), [lookup by position](../tests/ChangeReuse/TreeNavigation.cs) |
| Several missing values, restoring after a schema change and looking up fields with identical labels | [Identifying items to select again](../tests/SelectionContracts/SelectionScreen.cs), [distinguishing added fields](../tests/SelectionContracts/StoredColumns.cs) |
| Distinct values with identical display text, separate views on each side, hidden fields and reuse of formatted output | [Price status](../tests/TypedPricing/PriceRecovery.cs), [changes and display nodes](../tests/DisplayContracts/DisplayChanges.cs), [comparison tables](../tests/RenderContracts/ComparisonLayout.cs) |
| Failing predicates, comparing against other inputs and failing comparers | [Tree reuse](../tests/ChangeReuse/ReuseBoundaries.cs), [engine regressions](../tests/StructuralView.EngineRegression/Program.cs) |
| Debugger previews | The [debugger attribute test](../tests/StructuralView.EngineRegression/DebuggerPreview.cs) reads properties referenced by attributes on internal types. It checks truncation of long strings and paths without triggering lazy evaluation or user-supplied formatting, translation, string conversion or comparison. It does not operate an IDE. |

## Reproduce the checks

[Set up the verification environment](verification.md) and run the following commands at the repository root. Run `SelectionContracts` for combinations of selections, `DisplayContracts` for order and visibility, or `RenderContracts` for table content. On Windows and Linux, regular .NET runs all three schema construction methods, covering **10,140 cases** for product IDs 1 and 2 per runtime. It also runs the equivalent-key, display, output and debugger checks on both platforms.

```sh
dotnet run --project tests/ChangeReuse -c Release -f net10.0
dotnet run --project tests/ChangeReuse -c Release -f net11.0
dotnet run --project tests/SelectionContracts -c Release -f net10.0
dotnet run --project tests/SelectionContracts -c Release -f net11.0
dotnet run --project tests/ExtensionScopes -c Release -f net10.0
dotnet run --project tests/ExtensionScopes -c Release -f net11.0
dotnet run --project tests/DisplayContracts -c Release -f net10.0
dotnet run --project tests/DisplayContracts -c Release -f net11.0
dotnet run --project tests/RenderContracts -c Release -f net10.0
dotnet run --project tests/RenderContracts -c Release -f net11.0
dotnet run --project tests/StructuralView.EngineRegression -c Release -f net10.0
dotnet run --project tests/StructuralView.EngineRegression -c Release -f net11.0
```

When a case in the exhaustive comparison fails, the error gives the schema construction method, selection and before and after input numbers. The numbers follow the zero-based order of `CombinationCases.Inputs()`. The tests use no random input.

On Linux x64, [AotSmoke](../tests/StructuralView.AotSmoke/Program.cs) runs **6,760 cases** for product IDs 1 and 2 under Native AOT using generated and handwritten definitions. The tests for reflection-based schema creation and debugger attributes run on regular .NET.

```sh
python3 eng/verify.py --aot
```

The [CI workflow](../.github/workflows/verify.yml) uses `python eng/verify.py` for the regular Windows and Linux checks. The projects above are executable programs, so `dotnet test` alone does not launch them.

For properties outside this finite set, [check generated inputs and surviving mutations](quality.md).
