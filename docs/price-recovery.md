# Find fields that recovered from an error

[日本語](price-recovery.ja.md) · [All guides](README.md)

Match two price lists by product ID. A search for `取込失敗` (“Import failed”) finds three products. Only product 7 went from an error to a usable price.

| Product ID | Before | After | Interpretation |
|---|---|---|---|
| 7 | Error displayed as `取込失敗` | 300.00 | Recovered from an error |
| 8 | Number 120.00 | Text `"120.00"` | The kind of value changed despite identical display text |
| 9 | Text `"取込失敗"` | 200.00 | Placeholder text became a number |
| 10 | 150.00 | Error displayed as `取込失敗` | New error |
| 11 | Price pending | 180.00 | A previously unavailable price arrived |

Each price is a scalar of type `StructureReportValue<decimal>`. When a read reaches that field, both an import error and a pending price have `StructureValueStatus.Present`. Distinguish these from a missing product (`Missing`), a null parent (`NullAncestor`) and an exception thrown by a getter. See [value states and reads](design.md#value-state-and-lookup-status).

## Run the example

[PriceRecovery.cs](../tests/TypedPricing/PriceRecovery.cs) includes the model, input price lists, formatting, search, recovery check, display and assertions. Run this command from the repository root.

```sh
dotnet run --project tests/TypedPricing -c Release -f net10.0
```

After the quote example, the program prints `価格が回復した商品 7` (“Price recovered for product 7”), a comparison table for previously pending prices, and a table for all products. The first table contains only product 11. The second also reports a change in product order.

## Search by text and check the direction of a change

In [the runnable search](../tests/TypedPricing/PriceRecovery.cs), `Price` is an alias for `StructureReportValue<decimal>`. For each `Modified` change `c`, test `c.Before?.Value is Price.Error && c.After?.Value is Price.Value`. Error → number counts as recovery. Number → error is a new failure. Error → different error still needs attention. An exception thrown by a getter interrupts evaluation. It does not create a `Price.Error`.

- Use `WhereDisplayValue` to search the text shown on screen. A match on either side of the comparison includes the product. Products 7, 9 and 10 qualify here.
- [`PriceRecovery.Check`](../tests/TypedPricing/PriceRecovery.cs) first filters `Changes` to `Modified` entries because the products also changed order. Count a recovery only when `Before` holds a `StructureReportValue<decimal>.Error` and `After` holds a `Value`. Matching just the text would include placeholders and new errors.
- For pending prices, use `Where` with the `Unavailable` reason code. The same products match in any display language. Inspect `Before` and `After` to determine the direction of the change.
- For product 8, the display reports `HasDisplayCollision` because the two values look identical. The comparison uses the underlying values before formatting.

To find all recoveries from an import error without searching display text, compare prices for all products. For each `Modified` change, check for `Error { Code: "IMPORT" }` before and `Value` after. Switching the UI language will leave the result unchanged.

The library cannot save predicate functions. The example saves and restores the selection of all prices. If users need to keep their search terms or status codes, store those in the application and reconstruct the predicates on restart.

<a id="accept-a-suppliers-custom-price-type"></a>

## Handle values and states in a custom type

The [supplier example](../tests/TypedPricing/SupplierPrice.cs) converts a `Rate` to `StructureReportValue<decimal>` when reading the scalar. This preserves the original model while distinguishing a regular price, placeholder text, a pending price and an error. The selected values have the converted type.

In the regular quote view, one rule compares both purchase and sale prices to two decimal places, rounding midpoints away from zero. The audit schema passes the purchase price field obtained at declaration to `WithComparer` for exact comparison. Other fields and the original view retain their rules.

| Change | Regular view | Audit view |
|---|---|---|
| Both purchase and sale prices go from 100.001 to 100.002 | No changes | Only the purchase price changes |
| Purchase price goes from the number 100.001 to the text `"100.00"` | State change | State change, with `100.00` on both sides |

To keep the supplier's own type in the values you read, see the [`WithVariant` example](type-rules.md#preserve-a-custom-state-type-through-comparison-and-display).

The app defines price conversion and rounding. Its comparison rule IDs are `cent/v1` for amounts rounded to cents and `exact/v1` for exact comparison.

For a domain type you already own, [declare its normal numeric type and states](type-rules.md).
