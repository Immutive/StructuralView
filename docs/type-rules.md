# Choose how to read and compare existing types

[日本語](type-rules.ja.md) · [All guides](README.md)

`StructureSchema.From<T>(id, configure)` lets you set rules on an existing model using reflection. [Try a supplier price update](https://immutive.github.io/StructuralView/playground/?workflow=import).

## Defaults by declared type and overrides by member

| Decision | Example |
|---|---|
| One value or a group? | `AsScalar()` treats `Money` as one value. |
| Are the two prices equal? | `Equality(cents, "cent/v1")` compares at cent precision. |
| Which items correspond? | Choose an element key independently of the price rule. |
| How many digits appear? | Use a display format. |
| Can price be unavailable? | Declare the normal numeric type as well as the possible states. |

The audit compares purchases at full precision and sales to the nearest cent. Both fields return `Money`. Run this `Program.cs` in a [console app](package-usage.md).

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Immutive.StructuralView;

static decimal Cent(Money price) =>
    Math.Round(price.Amount, 2, MidpointRounding.AwayFromZero);

// Round for both equality and hashing so equal prices have equal hashes.
// 等価な価格が同じハッシュ値になるよう、両方でセント単位に丸めます。
var cents = EqualityComparer<Money>.Create(
    (a, b) => Cent(a) == Cent(b), price => Cent(price).GetHashCode());

var audit = StructureSchema.From<Quote>("quote", rules =>
{
    rules.For<Money>().AsScalar().Equality(cents, "cent/v1");
    var quote = rules.For<Quote>();
    quote.Member(x => x.Purchase).Equality(EqualityComparer<Money>.Default, "exact/v1");
    quote.Member(x => x.Reference).Include();
    quote.Member(x => x.Comment).Ignore();
});

var before = new Quote(new(100.001m), new(100.001m), "Q7", "下書き");
var after = new Quote(new(100.002m), new(100.002m), "Q7", "確定");
var purchase = audit.GetField(x => x.Purchase);
var sale = audit.GetField(x => x.Sale);
var change = audit.Compare(before, after).Changes.Single();
Console.WriteLine(change.Path[0].MemberId);  // purchase

var strict = audit.WithComparer(sale, EqualityComparer<Money>.Default, "exact/v1");
Console.WriteLine(strict.Select(purchase, sale).Compare(before, after).Changes.Count());  // 2
Console.WriteLine(audit.Compare(before, after).Changes.Count());                         // 1

readonly record struct Money(decimal Amount);
sealed record Quote(
    [property: StructureSchemaMemberId("purchase")] Money Purchase,
    Money Sale,
    [property: StructureSchemaIgnore] string Reference,
    string Comment);
```

`Cent` rounds 100.001 and 100.002 to 100.00, so only `purchase` changes. Comparing both fields at full precision gives `strict` two changes. The original `audit` still reports one.

`For<Money>()` applies to all fields declared as `Money`. `Member` and `GetField` require a direct field or property without conversions. `GetField` uses the model's declared ID.

`Equality(cents)` suffices for an in-memory comparison. To [compare saved definitions](restart.md), give each rule an ID and change that ID if its meaning changes. Two delegates with the same ID can still behave differently.

### Which rule wins?

To choose between `AsScalar()` and `AsStructure()`, use the first applicable rule.

1. `Member` or its `Elements`
2. `[StructureSchemaScalar]` or `[StructureSchemaStructure]` on the member
3. `For<T>()`
4. The same attributes on the type
5. Default shape for the type

Configure a list and its elements separately. Type attributes also apply to elements. A scalar has no children. Expanded objects skip the type's scalar comparer. Conflicting rules at one location and attempts to expand `int` fail before the first read.

- `Include()` reverses `[StructureSchemaIgnore]`. `Ignore()` prevents selection. An ignored key still matches elements.
- For generation, use attributes and an object root. For handwritten schemas, use `Scalar`, `Group` or `Repeat`.
- In any schema, apply `WithComparer` and `WithFormat` before `Select`. The source schema and its field handles' `Info` stay unchanged.

## Match and read elements differently in two lists

**Which product is this?** In the [supplier import](../examples/Workflows/Import.cs), `KeyMember` matches the catalogue by SKU. `KeyBy` combines SKU and market in the regional list. Use [stable, unique, non-null keys](keys.md).

**Did its code change?** `Equality` compares the SKU field after matching. [Check a spelling change](../tests/TypedPricing/MatchingRules.cs) from `tea` to `TEA`.

| Match by SKU | Compare SKU text | Result |
|---|---|---|
| Exact | Ignore case | Remove one product and add another |
| Ignore case | Exact | Modify the code on one product |
| Ignore case | Ignore case | No changes |

The example's `Details<T>` helper infers `T` from `ImmutableArray<T>`. `Elements<T>()` requires the exact element type. A mismatch fails at definition time. Maps and sets have their own matching rules. Keep inputs and rules immutable.

### One package or two services?

For a package containing tracking and cooling, each level uses a different key.

| Question | Key to select | If you use the other key |
|---|---|---|
| Does the `Set` contain that package? | `Both` | `Track` is missing if only the bundle is sold |
| Does `Flags` include tracking? | `Track` | `Both` is missing because each bit has its own key |

[Check both missing keys in code](../tests/TypedPricing/MatchingRules.cs) · [Try other shipping options](https://immutive.github.io/StructuralView/playground/?workflow=inventory)

<a id="preserve-a-custom-price-state-through-comparison-and-display"></a>

## Preserve a custom state type through comparison and display

Run this second `Program.cs` to compare an amount with substitute text that looks the same.

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Immutive.StructuralView;

var source = StructureSchema.From<Quote>("prices", r => r.For<Rate>().AsScalar());
var price = source.GetField(x => x.Price);
var prices = source
    .WithVariant(price, x => (x.Status == Status.Amount, x.Amount))
    .WithVariantComparer(price, EqualityComparer<decimal>.Default,
        EqualityComparer<Rate>.Default, "amount-or-status/v1")
    .WithVariantFormat<Rate, decimal>(price,
        (amount, culture) => amount.ToString("F2", culture),
        (other, _) => other.Code);

var info = prices.GetField(x => x.Price).Info;
Console.WriteLine(info.ValueType == typeof(Rate));     // True
Console.WriteLine(info.BasicType == typeof(decimal));  // True
Console.WriteLine(info.IsNumeric);                     // True

var before = new Quote(new(Status.Amount, 100m));
var after = new Quote(new(Status.Text, Code: "100.00"));
var comparison = prices.Select(price).Compare(before, after);
var display = comparison.ForDisplay(new StructureStyle { Culture = CultureInfo.InvariantCulture });
Console.WriteLine(display.Before.Values.Single().Text);  // 100.00
Console.WriteLine(display.After.Values.Single().Text);   // 100.00
Console.WriteLine(comparison.Changes.Single().Kind);     // Modified

enum Status { Amount, Text, Pending, Error }
sealed record Rate(Status Status, decimal Amount = 0m, string? Code = null);
sealed record Quote(Rate Price);
```

Both values display as `100.00`. Changing the state from an amount to text yields `Modified`.

- `WithVariant` extracts an ordinary value. `Read`, selection and comparison keep the original `Rate`. A stored null skips extraction. For a nullable basic type, `(true, null)` represents an ordinary null. [StructureReportValue](price-recovery.md) includes an extractor.
- `WithVariantComparer` compares two ordinary values using the basic type and two other states using the original type. An ordinary value always differs from any other state. `WithVariantFormat` chooses the formatter independently.
- Rebuild rules before restoring selections. Saved selections omit functions. The [definition](restart.md) records an explicit `Equality` policy ID separately from key matching.
- `WithContract` retains an omitted comparison ID and replaces other IDs. `WithComparer` and `WithVariantComparer` clear an omitted ID. [Verify IDs and results](restart.md#audit-rules-and-field-ids-during-upgrades).

## Run the checks

Run the [type and member rule tests](../tests/TypedPricing/TypeRules.cs) and [custom state tests](../tests/TypedPricing/StatefulPrices.cs) together.

```sh
dotnet run --project tests/TypedPricing -c Release -f net10.0
dotnet run --project tests/TypedPricing -c Release -f net11.0
```

To distinguish a recovered price from a new failure, [check both states](price-recovery.md).
