# Share calculated fields across collections

[日本語](bulk-pricing.ja.md) · [All guides](README.md)

An estimate uses the same `Charge` type for parts and labor. Both lists contain ID 7. Only the parts change order. Compare two revisions by selecting the subtotal and tax-inclusive total for part 7 and the tax-inclusive total for labor entry 7.

| Selected field | Before | After |
|---|---:|---:|
| Subtotal for part 7 | 200 | 300 |
| Total for part 7 | 220 | 330 |
| Total for labor entry 7 | 550 | 1,100 |

Use [`Extend`](extensions.md) for one placement. Use `ExtendAll` when the same calculation belongs wherever `Charge` appears. Here the path is `Parts → Charge 7 → subtotal and total` or `Labor → Charge 7 → total`. Each selected element is converted on demand, once per side, even if you read both totals.

## Run the example

The C# block below is a complete `Program.cs` for [a console app using this version of the package](package-usage.md). To run [the same example in the repository](../tests/ExtensionScopes/BulkPricing.cs), use the following command.

```sh
dotnet run --project tests/ExtensionScopes -c Release -f net10.0
```

```csharp
using Immutive.StructuralView;

BulkPricing.Check();

[GenerateStructureSchema("estimate")]
internal sealed record Estimate(Charge[] Parts, Charge[] Labor);

internal sealed record Charge([property: StructureSchemaKey] int Id, int Quantity, decimal UnitPrice);

[GenerateStructureSchema("prices")]
internal sealed record Prices(decimal Subtotal, decimal Total);

internal static class BulkPricing
{
    internal static void Check()
    {
        var calls = 0;
        Prices Calculate(Charge charge)
        {
            calls++;
            var subtotal = charge.Quantity * charge.UnitPrice;
            return new(subtotal, subtotal * 1.1m);
        }

        var estimate = Estimate.StructureSchema.ExtendAll(
            Prices.StructureSchema, (Charge c) => Calculate(c), out var prices);
        var subtotal = prices.Get(Prices.StructureFields.Subtotal);
        var total = prices.Get(Prices.StructureFields.Total);
        // The key is local to each list. Select parts and labor separately.
        // 同じキーでも、部品と作業は別々に選びます。
        var part = Estimate.StructureFields.Parts.ByKey(7);
        var labor = Estimate.StructureFields.Labor.ByKey(7);
        var selected = estimate.Select(part.Get(subtotal), part.Get(total), labor.Get(total));

        var before = new Estimate([new(7, 2, 100m), new(8, 1, 80m)], [new(7, 1, 500m)]);
        var after = new Estimate([new(8, 1, 80m), new(7, 3, 100m)], [new(7, 2, 500m)]);
        var comparison = estimate.RestoreSelection(selected.SaveSelection()).Compare(before, after);
        if (calls != 0) throw new Exception("選択時に計算しました。");
        // Enumerating changes converts ID 7 once per list on each side.
        // 変更を列挙したときに、各一覧の ID 7 を改訂前後で 1 回ずつ変換します。
        var changes = comparison.Changes.ToArray();
        if (calls != 4 || changes.Length != 3
            || !changes.Any(c => c is { Before.Value: 200m, After.Value: 300m })
            || !changes.Any(c => c is { Before.Value: 220m, After.Value: 330m })
            || !changes.Any(c => c is { Before.Value: 550m, After.Value: 1100m }))
            throw new Exception("部品と作業の計算結果が一致しません。");
        Console.WriteLine("部品と作業の同じ ID を別々に計算し、変更 3 件、変換 4 回を確認しました。");

        var shared = Estimate.StructureFields.Parts.Source.Element;
        var byDefinition = Estimate.StructureSchema.ExtendShared(
            shared, Prices.StructureSchema, Calculate, out var sharedPrices);
        var gross = sharedPrices.Get(Prices.StructureFields.Total);
        var amounts = byDefinition.Select(part.Get(gross), labor.Get(gross));
        if (!amounts.Read(after).Values.Select(v => (decimal)v.Value!).SequenceEqual([330m, 1100m]))
            throw new Exception("定義を共有する部品と作業の税込額が一致しません。");
    }
}
```

## Choose where to add calculations

- `ExtendAll` targets every placement whose original declared type is `Charge`. Specify `Charge` on the input parameter of the conversion function to select that type.
- `ExtendShared` targets only placements that use the definition you pass. Here the generator uses the same definition for parts and labor. In the [address example](../tests/ExtensionScopes/BulkViews.cs), shipping and billing share a definition. The registered address has a separate definition for the same type and remains unchanged.
- Both operations include recursive references. A bulk extension requires one or more scalar fields directly under the root. For a model containing child groups or repeats, [choose each destination with `Extend`](extensions.md).

The pricing schema ID identifies the extension. A field with a [stable ID](stable-ids.md) in the pricing model would assign that ID to multiple placements, so bulk extension rejects it. A conflicting member or duplicate extension ID at the destination also causes an error during schema construction.

The pricing model's labels, formats, comparers, units and calculation rule IDs apply to all destinations. Use `prices.Get` to choose a pricing field, then `part.Get` or `labor.Get` to specify the target. After an app restart, [register the same definitions and conversion before restoring the selection](restart.md).

## When calculations run

In the first comparison, both part 7 and labor entry 7 need conversion on each side, for a total of four calls and three changes. The Japanese console message confirms these counts. The subtotal and total of the same part share one conversion. Part 8 skips the conversion, although matching may require reading keys from unselected parts. The later `Read` starts a separate evaluation.

The [input sharing and failure tests](../tests/ExtensionScopes/BulkViews.cs) show that each location gets its own conversion even when multiple locations share an input instance. If a conversion throws, the other fields at that location report the same failure. A null parent skips the conversion. A null conversion result causes `InvalidOperationException`. Keep inputs, keys and pricing values immutable while using the results. The example uses `calls` for verification only. The counter has no effect on the amounts.

## Compare with individual extensions

The [measurement example](../tests/ExtensionScopes/Measurements.cs) changes quantities on 16 of 256 parts and sums the differences in subtotals and totals. It uses the same pricing model and data for an individual `Extend`, type-based `ExtendAll` and definition-based `ExtendShared`.

```sh
dotnet run --project tests/ExtensionScopes -c Release -f net10.0 -- --measure-bulk
dotnet run --project tests/ExtensionScopes -c Release -f net11.0 -- --measure-bulk
```

`one256` selects only ID 1. `all256` selects all parts. The summed differences are 210 and 3,360 respectively. Both cases read 512 keys across the two revisions. The conversion counts are 2 and 512. The benchmark checks totals and call counts before reporting the median of 13 samples after warmup. Compare execution times and allocations in the same environment.

For an expensive price lookup, [choose where to share its result](views.md).
