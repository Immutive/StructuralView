# Measure comparison and display performance

[日本語](README.ja.md) · [All guides](../docs/README.md) · [Project overview](../docs/overview.md)

The standard checks use an order with 512 lines. They measure how much it costs to count changes once, stop at the first change or keep details for reuse. Timing excludes input construction and correctness checks. Display tests change the language and number format while reusing the same comparison.

**Match the measurement to your operation.** The most recent competitor record here uses `0.4.0-alpha.1` (52884938f6e1). This table has no competitor run for the final v0.4.0 binary.

| Question | What to measure |
|---|---|
| Did anything change? | `HasChanges` can stop at the first change. |
| How many changes? | Compare a full `VisitChanges` pass with enumerating `Changes` to count them. |
| Which details can the screen reopen? | Measure building the result, then reusing the same details, separately. |

`B/op` counts bytes allocated per operation. Retained bytes refer to objects still reachable while a result is kept. Measure that separately before caching results in a UI.

Start with the [reproduction steps](#reproduce-the-standard-checks). For a single pass, compare [`VisitChanges` and `Changes.Count()`](#baselines-and-scope). For multiple screens using the same result, see [display tree reuse](#reusing-a-display-tree). The [entry point](StructuralView.Benchmarks/Program.cs) lists the command-line options.

## Comparisons with other implementations

The [comparison procedures and feature matrix](Competitors/README.md) cover unit price differences with diff libraries and calculated amounts with mappers, dictionaries, JSON and XML. Run these benchmarks manually when assessing release candidates or after substantial changes. Keep links to the results here.

| Start (UTC) | Version and commit | Report (Japanese) | Data |
|---|---|---|---|
| 2026-12-17 23:34 | 0.4.0-alpha.1 (52884938f6e1) | [Selection, comparison rules and calculated fields before v0.4.0](Competitors/results/2026-12-17T233433Z-52884938f6e1/README.md) | [All measurements](Competitors/results/2026-12-17T233433Z-52884938f6e1/measurements.tsv) |
| 2026-12-16 23:37 | 0.3.0-alpha.1 (5d423145fb45) | [After changing how lines with gaps in their IDs are matched](Competitors/results/2026-12-16T233718Z-5d423145fb45/README.md) | [All measurements](Competitors/results/2026-12-16T233718Z-5d423145fb45/measurements.tsv) |
| 2026-12-16 22:51 | 0.3.0-alpha.1 (bb22518c0c76) | [Changes, computed fields and notifications](Competitors/results/2026-12-16T225112Z-bb22518c0c76/README.md) | [All measurements](Competitors/results/2026-12-16T225112Z-bb22518c0c76/measurements.tsv) |

**Historical example for the next two paragraphs.** [0.3.0-alpha.1, 5d423145fb45](Competitors/results/2026-12-16T233718Z-5d423145fb45/README.md), Linux x64, Xeon Platinum 8573C, SDK 11.0.101, .NET 10.0.16 and 11.0.1. Compare the same operation on the same runtime.

At commit `5d423145fb45`, obtaining all 103 unit price changes among 1,024 lines took 200 µs on .NET 10 and 246 µs on .NET 11 with a generated StructuralView schema. Three external libraries measured on the same input took 516–4,394 µs and 513–4,606 µs respectively. The additional information returned varies by library. When only the count was needed, `VisitChanges` took 73–74 µs.

For 1,024 calculated amounts with only the last amount changed, a specialized dictionary implementation assuming identical sets of IDs took about 12 µs. StructuralView took 128–159 µs. Compared with the previous run, StructuralView allocated 44,384 fewer bytes per operation in each of three scenarios (no changes, last only and all lines changed).

<a id="matching-lines-with-gaps-in-their-ids"></a>

## Matching elements with gaps in their IDs

The [before and after measurements and reproduction steps](results/2026-12-16-keys-5d423145fb45/README.md) cover consecutive IDs, regular gaps, irregular gaps, unsorted IDs and reversed order. In [this benchmark](StructuralView.Benchmarks/KeyedAmounts.cs), comparing 1,024 line amounts allocated about 60% less memory when both inputs had the same ascending sequence of integer IDs with gaps. Run it separately from the standard checks at the repository root.

```sh
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --keys
```

## Reproduce the standard checks

Install the SDK specified by [global.json](../global.json) and the .NET 10 runtime. Run these commands at the repository root. The library and generator build from the same source tree. No dedicated benchmarking package is required.

```sh
dotnet --info
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release --no-build -- --verify
```

The default target is .NET 10. Install the .NET 11 runtime as well to run the `net11.0` commands below. To read the saved output as TSV, skip lines starting with `#`, which report the environment and check results. For timing comparisons, repeat runs on the same machine with other workloads paused. Record the SDK, runtime, CPU and GC settings.

<a id="sharing-a-price-between-amount-and-tax"></a>

## Sharing one value across calculations

The [price sharing benchmark](price-sharing.md) compares separate lookups for each field, an application that prepares a `Lazy` for every line and a typed `Extend` that converts selected lines.

<a id="visiting-an-array-of-10000-lines"></a>

## Visiting an array of 10,000 elements

The [positional matching example](StructuralView.Benchmarks/ArrayVisitors.cs) applies a hand-written schema (`defined`) and a generated schema (`generated`) to the same array. For a zero-based index `i`, the ID is `i`, price is `i + 0.5` and weight is `2 × i`. Only the price changes, increasing by 1. The two sides use separate arrays and line instances even when their values are equal.

In this example, `VisitValues` and `VisitChanges` resolve each field's type and getter once before traversing the array. This path applies to elements matched by position with one to four direct scalar fields, default comparison and the same read and comparison order. Four is an internal limit on the size of the code the JIT generates. Schemas can contain any number of fields.

If the visitor encounters a null element, ordinary tree traversal continues from that position. Key matching, comparisons of selected fields, cases requiring cycle detection and Native AOT also use ordinary traversal. The [tests for early termination, exceptions and event order](../tests/SelectionContracts/ArrayVisits.cs) cover a single pass. `Read` and `Compare` share values and changes through the tree for reuse.

```sh
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net10.0/StructuralView.Benchmarks.dll --array
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror -p:BenchmarkFramework=net11.0
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net11.0/StructuralView.Benchmarks.dll --array
```

| Operation | Expected result |
|---|---|
| `array/values` | The 30,000 values sum to 199,985,000. |
| `array/values-first` | Stop after receiving the first ID, 0. |
| `array/changes` | The 1,000 lines at indices divisible by 10 change. The sum of the differences is 1,000. |
| `array/equal` | Check all equal elements and report zero changes. |
| `array/changes-first` | Stop at the first change in `array/changes`. The difference is 1. |
| `array/changes-last` | Change only the last line and stop at the first change. The difference is 1. |

A visitor struct passed by `ref` checks counts, sums and whether the traversal completed or stopped. `array/startup` measures three separate process runs from the first schema access through the end of `array/changes`. Input construction is outside the timed region. Other rows reuse the schema, warm up and measure seven pairs with alternating order. For array traversal, the iteration count increases until a sample takes about 20 ms or more, up to 16,384 iterations.

`time_ratio` and `alloc_ratio` use `defined` from the same run as the baseline. To compare commits, use the same environment and compare median time (µs) and allocation (bytes per operation) for `generated`, along with the size of the generated `OrderBatch` source. The `--verify` checks exclude this benchmark.

<a id="comparing-the-same-immutable-order"></a>

## Comparing the same immutable input

The [identity benchmark](StructuralView.Benchmarks/SnapshotComparison.cs) uses orders of 4,096 lines. It compares one order with itself (`same`), then compares independently constructed orders with a unit price change only on the first (`first`) or last (`last`) line.

```sh
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net10.0/StructuralView.Benchmarks.dll --identity
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror -p:BenchmarkFramework=net11.0
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net11.0/StructuralView.Benchmarks.dll --identity
```

Each iteration calls `Compare` and counts changes. The four scopes are the entire order (`full`), all unit prices (`all`), the first unit price at key 7 (`one`) and lines priced at least 1200.5 (`where`). When the first price goes from 1,200 to 1,200.5, that line matches the filter only after the change. Selecting just key 7 excludes the change to the last line.

`all/reuse` passes the same previously read tree as both arguments to `CompareTrees` on each iteration. `all/read-once` calls `Read` once per iteration and passes its result on both sides. Timing excludes schema construction, displaying details and input lifetime checks. A [separate weak reference test](../tests/ChangeReuse/SnapshotSharing.cs) checks lifetime when only one side is retained.

<a id="generated-schemas-stable-ids-and-stateful-prices"></a>

## Generated schemas, stable IDs and custom value states

```sh
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --definitions
```

The [inventory benchmark](StructuralView.Benchmarks/Definitions.cs) selects the same coordinate, delivery options and component. It expects three changes using a generated schema, reflection and a generated schema with a stable ID. `compare` starts with the inputs. `compare-trees` makes a fresh comparison from two previously read trees each time. The initial cost of building the schema and selecting fields is excluded.

`check-translations` checks for missing translations without reading input data. With no explicit translation keys in this example, it measures the cost of walking the schema. `scalar` and `variant` use the same custom price type. Only `variant` registers how to extract a normal value. Each time is the median of seven samples. For adding calculations in bulk or individually, see [the separate comparison](../docs/bulk-pricing.md).

## Reopening a saved screen

The [restore benchmark](StructuralView.Benchmarks/Restore.cs) selects 1, 16 or 128 unit prices by key from an order of 300 lines. Before timing, it checks that it can read the prices in the order in which they were saved.

```sh
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --restore
```

`select` builds a selection from prepared field requests. `save` converts the selection to JSON. `restore` reads that JSON, checks for duplicates, validates keys and matching rules, and restores the selection.

`export-parts` and `restore-parts` measure exporting and restoring [a selection split into columns](../docs/selection-parts.md). Database I/O is excluded. `verify+restore` also loads the saved definition and compares it with the current schema. `read` reads the order with a restored selection and counts the unit prices retrieved. File I/O, order creation and startup are excluded. The results report the median time and allocated bytes per operation over seven samples.

### Save the same selection with two versions

Download the [v0.3.0 package](https://github.com/Immutive/StructuralView/releases/tag/v0.3.0) to `artifacts/baseline`. The [manual comparison](StructuralView.Benchmarks/Restore.cs) checks the package SHA-256 and loads the same generated client with each DLL. It checks for identical JSON and the expected prices in order before timing `SaveSelection`. A short run in separate processes showed large timing variations, so the paired run alternates versions in one process. This measurement runs on demand.

```sh
package=artifacts/baseline/Immutive.StructuralView.0.3.0.nupkg
project=benchmarks/StructuralView.Benchmarks
for target in net10.0 net11.0; do
  dotnet build "$project" -c Release -p:BenchmarkFramework="$target" -warnaserror
  for trial in 1 2 3; do
    dotnet "$project/bin/Release/$target/StructuralView.Benchmarks.dll" --save-pair "$package"
  done
done
```

On 2026-12-17 we compared v0.3.0 (`fef8644`) with `ab04ed7` using the benchmark from `af0cfe2` on Debian 13 x64, SDK 11.0.101, workstation GC, pinned to one logical CPU. Each entry is the median of three process medians, each based on seven samples after warmup. [Individual results](results/2026-12-17-save-ab04ed7217b5.tsv) show the variation on this shared machine. Timing excludes setup, validation and disk I/O. For 128 prices, allocations fell by 18.5% on both runtimes. The one-price median on .NET 10 increased by 0.180 µs.

| Runtime | Prices | v0.3.0 µs | ab04ed7 µs | v0.3.0 B | ab04ed7 B |
|---|---:|---:|---:|---:|---:|
| 10.0.16 | 1 | 3.753 | 3.933 | 1,328 | 1,056 |
| 10.0.16 | 16 | 38.841 | 25.958 | 14,944 | 12,152 |
| 10.0.16 | 128 | 299.964 | 192.474 | 116,808 | 95,200 |
| 11.0.1 | 1 | 2.780 | 2.044 | 1,328 | 1,056 |
| 11.0.1 | 16 | 28.248 | 20.627 | 14,944 | 12,152 |
| 11.0.1 | 128 | 220.078 | 155.595 | 116,808 | 95,200 |

## Reusing a display tree

The [display benchmark](StructuralView.Benchmarks/Display.cs) measures scanning the unit price strings on both sides in a custom UI.

```sh
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --display
```

The selection covers unit prices for 512 lines. Scenarios change eight lines, change all lines, add all lines or remove all lines. The UI language is Japanese and number formatting is German. Timing starts after the first display, including reading children of added and removed lines.

| Operation | Timed work |
|---|---|
| `display` | Create a display tree from the comparison using `ForDisplay` and sum the lengths of `Text` across `Values` on both sides. |
| `display-reuse` | Keep the display tree and calculate the same sum again. |

For both rows, `live_B` estimates the additional memory retained by the display comparison when the original comparison is already retained. There are zero new input reads or comparisons. This measurement excludes UI drawing. The following sections describe the conditions for `--verify`.

## Inputs and preliminary checks

For each zero-based index in the [input](StructuralView.Benchmarks/Orders.cs), the ID equals the index plus 7, the unit price is 1,200 plus the index and quantity is 1. Create separate arrays and lines for each side. On affected lines increase only the unit price by 0.50. The order and key sets are identical.

- `index` matches by position and `key` matches by ID. `full` compares unit price and quantity for every line. `price` selects only unit prices across all lines. The counters distinguish reading the ID from reading values.
- `None` leaves all lines unchanged. `First` and `Last` change only the first or last line. `Sparse` changes every 64th line starting at index 31 (eight of 512). `All` changes every line.
- Checks cover 200 conditions with input sizes 0, 1, 2, 63, 64, 65, 255, 256, 257 and 512, including small inputs and the boundaries at 64 and 256. They check each change's kind, path, old and new values, order, stopping position and evaluation counts. Timed runs use 512 lines.
- `Sparse` uses three UI language and number format pairs, `ja-JP/ja-JP`, `en-US/en-US` and `ja-JP/de-DE`. Checks cover the translated unit price label and old and new number formatting. The returned string and `StringWriter` output must match in full with LF line endings.

## Baselines and scope

The [benchmark driver](StructuralView.Benchmarks/Scenario.cs) checks that the two methods in each pair produce the same result on the same input. `time_ratio` and `alloc_ratio` divide the candidate median by the baseline median under the same conditions.

| Baseline | Candidate | Result per operation | Time ratio limit |
|---|---|---|---:|
| count | visit | Count changes via `Compare(before, after).Changes.Count()` or `VisitChanges`. | 1.5 |
| has | stop | Detect any changes via `HasChanges` or `VisitChanges` stopping at the first change. | 2 |
| details | reuse | Aggregate line positions and old and new unit prices using a new comparison or one already enumerated. | 0.5 |
| markdown | writer | Produce a string with `RenderMarkdown` or `WriteMarkdown` from the same previously enumerated comparison. | 2 |
| warm/Reflection | warm/generated | Count changes in a new comparison using previously built schemas. | 2.5 |

The [generation and reflection benchmark](StructuralView.Benchmarks/Startup.cs) covers all fields of the same annotated order, matching by key and enumerating `Sparse` changes. For `startup` each method runs three times in separate processes. Timing begins with the first schema access after input construction and ends after enumeration. Build time and process launch are excluded. Generated bytes and line counts come from the actual compiler output.

## Measurements and regression checks

- The [measurement code](StructuralView.Benchmarks/Measurements.cs) runs on one thread with tiered compilation disabled. Normally it performs three warm-ups, then doubles `iterations` until a sample takes about 2 ms or more, up to 16,384 iterations. Seven pairs run in alternating order. Median, minimum and maximum times are in microseconds per operation.
- `B/op` is the median increase in `GC.GetAllocatedBytesForCurrentThread()` divided by the number of iterations. To estimate `live_B`, keep the input and schema alive and add eight independent results. Measure the change in heap usage after full garbage collection, excluding fragmentation, and divide by eight. Use the median of three runs and clamp negative estimates to zero. Both detail rows report the retained size of a single comparison. Output measurements retain just the rendered string. A dash marks operations such as a count or Boolean result whose retained size was not measured. Garbage collection can affect these estimates.
- `keys`, `prices` and `quantities` count reads of keys, unit prices and quantities across both sides. `equals` counts value comparisons and excludes key hash calculations. Display and repeated enumeration must leave all counters at zero. Generated and reflection comparisons run without counter wrappers and show a dash in those columns.
- A correctness failure always stops the run. `--verify` also limits allocations and generated source size. If at least five of seven pairs exceed the time ratio limit, the benchmark quadruples the iterations and reverses the starting order. At least five violations on the second pass fail the check. Startup time and retained memory fall outside these checks. A slowdown common to both paths can go undetected by the ratio alone.

Allocation limits include headroom above the measured values for 512 lines. C is the number of changes. All limits below are in bytes.

| Operation | Limit |
|---|---:|
| visit, stop | 6,500 + 7,000 for keyed matching + 4,500 for price selection |
| count | 50,000 + min(20,000, 2,000 × C) + 1,600 × C |
| details | count limit + 400 × C |
| has / reuse | 50,000 / 512 |
| markdown, writer | 65,000 |
| startup / warm | 1,000,000 / 100,000 |
| Generated order source | 8,192 |

## Example results

These measurements used the StructuralView 0.1.0 sources on 2026-12-14. The environment was Debian 13 x64, Intel Xeon Platinum 8573C, `DOTNET_PROCESSOR_COUNT=2`, workstation GC, SDK 11.0.101, runtime 10.0.16 and Microsoft.CodeAnalysis.CSharp 4.14.0 as a generator build dependency.

The `key/price/Sparse` case selects unit prices from 512 keyed lines. It uses Japanese labels and German number formatting. Ratios use the corresponding baselines above.

| Operation | Median µs | Range µs | Time ratio | Allocated B | Allocation ratio | Retained B | Key reads | Price reads | Value comparisons |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| count | 91.787 | 83.360–110.344 | 1 | 54,232 | 1 | — | 1,024 | 1,024 | 512 |
| visit | 39.303 | 37.049–47.062 | 0.428 | 12,760 | 0.235 | — | 1,024 | 1,024 | 512 |
| has | 28.289 | 23.671–51.852 | 1 | 18,936 | 1 | — | 1,024 | 64 | 32 |
| stop | 20.969 | 17.788–24.858 | 0.741 | 12,760 | 0.674 | — | 1,024 | 64 | 32 |
| details | 90.430 | 86.695–129.375 | 1 | 60,632 | 1 | 55,248 | 1,024 | 1,024 | 512 |
| reuse | 0.410 | 0.400–0.555 | 0.00454 | 40 | 0.00066 | 55,248 | 0 | 0 | 0 |
| markdown | 54.102 | 50.175–57.788 | 1 | 35,696 | 1 | 1,616 | 0 | 0 | 0 |
| writer | 55.439 | 50.785–74.976 | 1.02 | 35,696 | 1 | 1,616 | 0 | 0 | 0 |

For this input, counting changes with `visit` allocated about 24% as much as `count`. Reusing details retained approximately 55 KB per comparison and allocated 40 B for each repeated enumeration. Selecting prices alone meant that quantity reads stayed at zero throughout.

With only the first line changed (`key/full/First`), `stop` read the unit price once on each side. With only the last line changed, it read 1,024 unit prices in total. Matching read 1,024 keys in both cases. Positional matching (`index`) needed no key reads.

For this order model the generator produced 76 lines of C# (5,725 B). Reflection produced no additional source. Initial access, including JIT time, had a median over three separate processes of 218.9 ms with reflection and 213.8 ms with generation (0.977×). Reusing schemas took 523.9 µs and 501.3 µs respectively (0.957×), both allocating 57,992 B. The observed ranges for reuse overlap (406–2,755 µs and 409–1,317 µs), so these results cannot establish which method is faster.

## Comparing commits

The [measurements and comparison log](https://github.com/Immutive/StructuralView/issues/68) use the same runtime and CPU, alternating which version runs first.

1. Build the baseline and candidate in separate directories in Release mode. In each, run `--verify`, `--array` and `--display` separately and save their standard output to different files. For changes involving calculations, also run [the price sharing benchmark](price-sharing.md) with `--pricing`.
2. Check that operation names, measurement procedures, counts, results and applicable read counts match. Run both versions in sequence for each pair. Compare the median of `median_us` and `B/op` over three runs per version. For a cross-version time ratio, divide candidate time by baseline time for the same operation. The TSV column `time_ratio` compares two methods within a single run.
3. Separate counting changes from retaining and reusing details. If unchanged paths also slow down, repeat with matched load, runtime and GC settings. Keep the limits unchanged until repeated measurements support a revision.

CI uses the `--verify` conditions above. `--array`, `--display` and `--pricing` are for targeted investigations. The environment and which results stay alive affect the readings. These manual measurements, startup time and retained memory do not determine CI pass or failure.

Before applying a ratio to your application, [check which results the implementations return](Competitors/README.md).
