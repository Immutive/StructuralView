# Compare change detection and calculated fields across implementations

[日本語](README.ja.md) · [Benchmarks](../README.md) · [All guides](../../docs/README.md)

To notify a customer about an order update, you may only need to know whether anything changed. An audit needs the affected lines and their old and new values. We compare time and allocations for **operations that answer the same question with the same input**.

[Results index](../README.md#comparisons-with-other-implementations) · [Reports by date](results/) · [Workflow history](https://github.com/Immutive/StructuralView/actions/workflows/competitors.yml)

For a changed unit price, start with the difference column. For a calculated amount, start with retrieval. Check which matching or aggregation steps your app must supply. In [the report for 52884938f6e1](results/2026-12-17T233433Z-52884938f6e1/README.md), compare ratios for matching results on the same runtime, input and operation. Leave conditions skipped for resource limits unranked.

## What the comparison covers

★ means the library performed the operation. ○ includes application code. A dash (—) marks work outside the scope of these tests. The table makes no claims about untested capabilities.

| Implementation | Unit price changes | Read amount | Match amounts by ID | Compare four fields and reuse results | Select IDs and computed fields |
|---|---|---|---|---|---|
| StructuralView | ★ | ★ | ★ | ★ | ★ |
| CompareNETObjects | ★ | — | — | — | — |
| SmartObjectDiffKit | ★ | — | — | — | — |
| ObjectDiff.Net | ★ | — | — | — | — |
| aqua-graphcompare | ★ | — | — | — | — |
| Mapster, Mapperly | — | ★ | ○ Dictionary | ○ | — |
| Mapster + CompareNETObjects | — | — | ★ | — | — |
| DeltaMapper, JetMapper | — | ★ | — | — | — |
| Mapsicle.Audit | — | ★ | — | ★ | — |
| Dictionary | — | — | ○ | — | — |
| Two JSON configurations, XML | — | — | ○ | — | — |
| GraphQL.NET | — | — | — | — | ★ |

<a id="did-a-lines-unit-price-change"></a>

### Did a value in a specific element change?

The [difference benchmarks](Diff/DiffCases.cs) use 128, 1,024 and 4,096 lines. At index `i`, the ID is `50000 + i` and the unit price is `i + 1`. A changed price flips sign. The five patterns are no changes, first line only, last line only, every tenth line starting at zero, and all lines. The two immutable inputs are distinct instances with the same unique keys in the same order.

| Operation | Requested result | Timed work |
|---|---|---|
| `full` | All changes | StructuralView calls `Changes.ToArray()`. Each other implementation returns its full comparison result. Extra details vary by library. |
| `count` | Number of changes | Get the count from each implementation. Measure both enumeration and `VisitChanges` for StructuralView. |
| `any` | Whether anything changed | StructuralView uses `HasChanges` or stops `VisitChanges` at the first notification. CompareNETObjects caps differences at one. The other implementations inspect the comparison result. |

The baseline uses a generated StructuralView schema. The benchmark also measures a schema built with reflection. CompareNETObjects ignores collection order and specifies the ID in `CollectionMatchingSpec`. SmartObjectDiffKit uses `DiffKey`, ObjectDiff.Net uses `MatchCollectionElementsByKey`, and aqua-graphcompare uses `ObjectKey`.

Before timing, the benchmark checks the change kind, line ID, field, old and new values, count and existence of changes. If an external implementation disagrees, all three operations for that condition are excluded as `incompatible`. To limit memory use, the benchmark skips aqua-graphcompare for inputs over 128 lines and records `budget`. An unexpected exception or a mismatch in the baseline fails the run.

The [behavior checks](Diff/Features.cs) cover duplicate ID 73, a three-line reorder, simultaneous additions, removals, price changes and reordered surviving keys, adding to an empty collection, adding or changing a child, missing and null dictionary values, and the values and shape of a rectangular array. Notification meaning and granularity vary, so the checks record the counts or exception names returned by each implementation.

<a id="read-and-compare-calculated-amounts"></a>

### Read and compare calculated values

The benchmark builds the [inputs and expected results](Views/ViewCases.cs) using quantity × unit price throughout. The StructuralView baseline uses a hand-written schema with a calculated field.

- [Single line](Views/SingleLine.cs). `read` gets the result of 2 × 20. `pair` compares it with 4 × 10 (unchanged) or 2 × 21 (40 → 42). For Mapster and [Mapperly](Views/LineMapper.cs), application code compares the projected integers. DeltaMapper includes creating the destination and applying the patch, Mapsicle.Audit includes conversion and change detection, and JetMapper includes creating a `Builder` for each input and reading the differences.
- [Collection](Views/KeyedAmounts.cs). `keyed` tests 128 and 1,024 lines with no changes, a change to the last line or changes to every line. Timing starts with conversion or document construction and ends with a list of changed IDs and their old and new amounts. The dictionary approach assumes unique, identical sets of IDs. Mapster with CompareNETObjects includes extracting IDs from paths. The JSON implementations construct objects keyed by ID directly. The XML implementation serializes the data and matches IDs with XMLUnit. Correctness checks also reverse the right side. Timed runs use the same order on both sides.
- [Four fields](Views/FourAmounts.cs). The fields in order are whole cases of 12, the excess amount above 100, the price band (unit price divided by 10 using integer division) and the amount. A changed input can leave all computed values unchanged or change only the first, only the last or all four. `four-any` tests for any change, `four-full` compares and aggregates all changes, and `four-reuse` aggregates a previously obtained result again. Application code compares and lists the results of Mapster and Mapperly.
- [Behavior checks](Views/ViewChecks.cs). These cover saving and restoring selections in StructuralView, GraphQL.NET queries, membership and order changes and applying JSON patches. Timings exclude network and file output.

## Reading the numbers

The [measurement code](Program.cs) excludes input construction and preliminary checks. Each comparison obtains a fresh result. Reuse is a separate operation. Reusable definitions, configuration and conversion functions are prepared in advance. Startup and JIT time are excluded.

For each of .NET 10 and 11 the runner starts four processes, alternating forward and reverse implementation order. It doubles the iterations for each condition until a batch takes about 2 ms or more, with a limit of 524,288 iterations. After two more warm-up batches, it records the median elapsed time and the median allocated bytes per operation over seven batches. Allocations cover managed memory on the current thread and exclude retained heap size after garbage collection.

The [set of conditions and behavior checks](matrix.py) defines the expected entries. The [report generator](report.py) checks for missing and duplicate entries, verifies the target runtimes and execution order, checks outcomes and validates measurement ranges. `measurements.tsv` reports medians across the four processes, minimum and maximum time, and the ratios of time and allocations to StructuralView for the same input and operation. `NA` marks a zero baseline or an excluded measurement. Compare measurements from the same environment and account for the information each operation returns.

## When to measure

- When you have a release candidate, check [the latest report](../README.md#comparisons-with-other-implementations) against it. If the code being measured or the conditions have changed, measure the proposed release commit.
- After substantial changes to key matching, lazy evaluation, change enumeration or computed fields, measure a representative commit after integration. Use the same benchmark code and environment to compare versions.
- When a product version, .NET version, input or validation rule changes, review the meaning of the results and any exclusions. Reuse an existing report for the same commit and conditions.

Run the [dedicated workflow](../../.github/workflows/competitors.yml) manually. Pull requests, pushes, schedules and releases do not start it automatically. Standard CI still runs [performance regression checks](../README.md) and [paired measurements against the published package](../../docs/assurance.md#measure-old-and-new-packages-with-identical-inputs). Ratios against third-party libraries have no bearing on whether a release passes.

## Run and record the benchmarks

Use Linux x64, the [pinned SDK](../../global.json), both the .NET 10 and 11 runtimes and Python 3.10 or later. Run commands from the repository root. The [benchmark project](Competitors.csproj) references the library and generator from the same commit and restores the [locked versions of external packages](packages.lock.json). Those dependencies stay outside the regular solution and the distributed package.

| Goal | Command | Destination |
|---|---|---|
| Check how aggregation handles invalid data | `python3 -m unittest discover -s benchmarks/Competitors` | Terminal, no external package restore |
| Check results and coverage during development | `python3 benchmarks/Competitors/run.py --check` | Terminal, no timing |
| Review measurements locally | `python3 benchmarks/Competitors/run.py` | `artifacts/competitors/` |
| Keep a report in Git | `python3 benchmarks/Competitors/run.py --record` | `benchmarks/Competitors/results/` |
| Validate a saved report | `python3 benchmarks/Competitors/run.py --verify "$REPORT_DIR"` | Terminal, no new measurements |

Set `REPORT_DIR` to the directory for one run, for example `REPORT_DIR=benchmarks/Competitors/results/2026-12-16T233718Z-5d423145fb45`.

For timing, start with a clean working tree and avoid other loads. Each run records the UTC timestamp and commit ID. Once all checks succeed, the script creates a new directory and leaves earlier reports intact.

On GitHub, select the branch or tag in [Actions → Competitors](https://github.com/Immutive/StructuralView/actions/workflows/competitors.yml) and choose **Run workflow**. Review the summary and artifact when the run finishes. One measurement, either local or on GitHub, is sufficient.

For a GitHub run, authenticate the GitHub CLI and set the shell variable `RUN_ID` to the number following `/runs/` in the workflow run URL. Run these commands at the measured commit to download the report into an empty temporary directory and check it.

```sh
download="$(mktemp -d)" &&
gh run download "${RUN_ID:?}" --name competitor-report --dir "$download" &&
python3 benchmarks/Competitors/run.py --verify "$download"/*
```

For downloaded results, check for a name collision and copy the timestamped directory under `$download` into `benchmarks/Competitors/results/`. A local run with `--record` writes directly there. In both cases add the entire result directory to Git and link it from the [English](../README.md) and [Japanese](../README.ja.md) indexes in the same PR. Recheck saved reports using the aggregation code from the measured commit. If validation rules change, measure again and keep the original tables intact.
