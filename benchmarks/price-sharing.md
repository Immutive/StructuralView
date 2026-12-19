# Measure the cost of sharing values across calculations

[日本語](price-sharing.ja.md) · [Benchmarks](README.md) · [All guides](../docs/README.md)

How often do you look up a price, and how much work do you do to share it? When you select one line from 512 to get its unit price, amount and tax, two lookups can suffice across the two orders. The cost still depends on how many lines you prepare for calculation.

Before comparing revisions, capture each price-list version in an immutable lookup. Save the version with each order and retain the corresponding prices for replay. A lazy getter that queries today's database or clock can give a different answer when you open details.

| Decision | Evidence |
|---|---|
| Where to share one lookup | Count calls, conversions and allocated bytes in this benchmark. |
| Whether this meets your latency budget | Measure fetching the versioned data and the end-to-end request in your own app. These calls simulate a lookup in memory. |

## Three approaches

The [benchmark](StructuralView.Benchmarks/PriceSharing.cs) applies hand-written schemas to the same input type. The amount is unit price × quantity. Tax is amount × 0.1. All calculations use `decimal` without rounding.

| Method | Where the lookup happens | How the application handles sharing |
|---|---|---|
| `scalar` | Inside each of three `Scalar` getters | Each getter looks up the unit price independently. |
| `lazy` | On first access to a `Lazy<decimal>` provided by the application | Wrap a single line using `MapSource`. In a collection, the `Repeat` getter uses `Array.ConvertAll` to create a line object and a `Lazy` for every element. |
| `extend` | In the input conversion passed to the typed `Extend` method | Add a calculation schema to the root for a single line or to the repeated field for a collection. The conversion reads the price for a selected line and stores it in the calculation model. |

Converting the entire collection is a choice in this implementation of `lazy`. Other uses of `Lazy` may allocate differently. With `extend`, fields share the result of converting a line within one evaluation. A single lookup in the conversion supplies all three fields. See the [typed calculation model](../docs/extensions.md).

## Inputs and checks

The single line has price 100 and quantity 2. The collection starts with 512 such lines with IDs from 0 to 511. The two orders use separate arrays and line instances. Line order and quantities remain unchanged. The new unit price on affected lines is 110. For eight changes the IDs are 0, 64, 128, 192, 256, 320, 384 and 448.

| `case` | One operation | `result` |
|---|---|---:|
| `read` | Call `Read` on one line and sum the three values. | 320 |
| `bykey` | Change eight lines. Count differences for the line selected with `ByKey(0)`. | 3 |
| `sparse` | Change eight lines and count differences across the entire collection. | 24 |
| `all` | Change all 512 lines and count differences across the entire collection. | 1,536 |

Before timing, the benchmark checks that the single-line values are 100, 200 and 20 in order. For each affected ID in a collection, it checks the field IDs and one `Modified` event per field, including the old and new values for unit price (100 → 110), amount (200 → 220) and tax (20 → 22). Each method must give the expected paths. For `extend` these include the calculation model namespace `catalog:pricing`. The timed collection comparisons count changes using `Compare(...).Changes.Count()`.

For example, `bykey` reads 1,024 keys across the two orders with any of the three approaches. `scalar` looks up six prices and performs no conversions. `lazy` performs two price lookups and converts 1,024 lines. `extend` performs two price lookups and converts just two lines. These counters separate the lines you use from the lines you prepare in advance.

## Reproduce the comparison

Install the [pinned SDK](../global.json) and the .NET 10 and 11 runtimes. Run the following from the repository root. Avoid running other builds or benchmarks at the same time.

```sh
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror -p:BenchmarkFramework=net11.0
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net10.0/StructuralView.Benchmarks.dll --pricing
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net11.0/StructuralView.Benchmarks.dll --pricing
```

With tiered compilation disabled, the benchmark warms up three times and takes nine samples per method, rotating the execution order. Each sample runs 1,024 iterations for `read`, 16 for `bykey`, three for `sparse` and two for `all`. Input arrays, schemas and selections are ready before timing. Each operation performs a new read or comparison.

- `median_us` and `B/op` are the medians of elapsed microseconds and bytes allocated on the current thread per operation. `time_ratio` and `alloc_ratio` use the `scalar` median for the same operation as a baseline of 1.
- `keys`, `prices` and `conversions` count key reads, price lookups and calculation objects created per operation. Collection counts include both sides. Even with a single `ByKey` selection, matching requires the keys on both sides.
- The lookup increments a counter and returns the price in the input. It incurs no external price list latency.
- Each sample checks the result and the read and conversion counts. This comparison runs separately from the [CI performance checks](README.md#measurements-and-regression-checks) and has no time or allocation thresholds.

## Interpreting the results

- For one line, `ByKey` limits price lookups and calculations to that line. Matching still reads keys from both collections. Building the whole calculation model up front also converts unselected lines.
- For the entire collection, both `lazy` and `extend` perform 1,024 price lookups. `extend` keeps the host and calculation schemas separate and includes the attachment point in the change path. Consider these features when assessing the cost of converting every line.
- `scalar` looks up each line's price three times to read the three fields. A memory access and a remote lookup can have very different costs. Include actual latency in your measurements if you use an external price list.

## Work the full comparison can skip

When a typed source such as an array supplies the lines and you select only direct scalar fields of a single calculation model across all lines, comparison can use each matched element's converted value directly. It still checks prices on unchanged lines. Detailed tree nodes are created on demand. If you open a screen after enumerating changes, it can use the same converted values.

A subset of keys, a mix of models or a list with a custom indexer uses the normal tree traversal. The [regression tests](../tests/TypedPricing/ViewComparisons.cs) cover additions and removals, null inputs and conversion results, stopping after the first change and reusing conversion failures.

To try this in code, [reuse a unit price across calculations](../docs/views.md).
