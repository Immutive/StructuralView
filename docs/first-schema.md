# Select fields and add calculations in C#

[日本語](first-schema.ja.md) · [All guides](README.md)

A quote has a unit price of 50 and a quantity of 2. Which fields should your app read? The **schema** defines the available fields and how to get their values. Each example calls `Read` on the same input.

To keep the same fields and change how you build the schema, [compare attributes, reflection and code](schema-sources.md).

[Create the FirstView console app and install the package](quick-start.md#add-the-package). Replace `FirstView/Program.cs` with **one** of the examples and run `dotnet run --project FirstView`. Each example is a complete file. C# puts the record declaration after the top-level statements.

## Declare fields with an attribute

When you own the model, add `[GenerateStructureSchema("quote")]` to the record. The generator builds `Quote.StructureSchema` and `Quote.StructureFields` at compile time. Select the unit price by its C# name.

```csharp
using Immutive.StructuralView;

var price = Quote.StructureFields.UnitPrice;
var schema = Quote.StructureSchema.Select(price);

var quote = new Quote(50, 2);
var result = schema.Read(quote);
Console.WriteLine(result.Values.Single().Value);

[GenerateStructureSchema("quote")]
public sealed record Quote(int UnitPrice, int Quantity);
```

```text
50
```

The selection contains one field, so `Single()` returns the unit price entry. For a full report, [compare two snapshots without selecting fields](quick-start.md#declare-the-model-and-compare-two-snapshots). You can also [declare keys and labels on properties](keys.md#declare-the-line-key-with-an-attribute).

## Choose fields at runtime

For a column picker, keep the full definition and call [`Select` for each choice](selection.md#let-users-choose-fields-at-runtime). `Quote` already has `UnitPrice` and `Quantity`. Use `Define` when deciding whether the schema itself contains `Quantity`. Use `Extend` to add `Subtotal` while keeping both original fields.

When a setting controls which fields exist, build the schema with `Define`. The record needs no attributes. Each `Scalar` pairs a field ID with a typed getter. `nameof` keeps the ID tied to the property name.

```csharp
using Immutive.StructuralView;

var schema = StructureSchema.Define<Quote>("quote", b =>
{
    b.Scalar(nameof(Quote.UnitPrice), q => q.UnitPrice);
    if (!args.Contains("--price-only"))
        b.Scalar(nameof(Quote.Quantity), q => q.Quantity);
});

var quote = new Quote(50, 2);
foreach (var field in schema.Read(quote).Values)
    Console.WriteLine($"{field.Path[0].MemberId} = {field.Value}");

public sealed record Quote(int UnitPrice, int Quantity);
```

```text
Quantity = 2
UnitPrice = 50
```

Here each field is a direct child of the quote, so `Path[0].MemberId` gives its ID. Run `dotnet run --project FirstView -- --price-only` to omit quantity from the definition. Only `UnitPrice = 50` remains. If you want to inspect an existing type by reflection, see [StructureSchema.From and type rules](type-rules.md).

## Extend a generated schema

For a report that also needs a subtotal, use `Extend`. It returns a new schema. Both the record and the generated schema keep their original two fields.

```csharp
using Immutive.StructuralView;

var schema = Quote.StructureSchema.Extend(b =>
    b.Scalar("Subtotal", q => q.UnitPrice * q.Quantity));

var quote = new Quote(50, 2);
foreach (var field in schema.Read(quote).Values)
    Console.WriteLine($"{field.Path[0].MemberId} = {field.Value}");

[GenerateStructureSchema("quote")]
public sealed record Quote(int UnitPrice, int Quantity);
```

```text
Quantity = 2
Subtotal = 100
UnitPrice = 50
```

Here `Subtotal` names a new field. For a typed calculation model, [try example 16](https://immutive.github.io/StructuralView/playground/?case=16&value=50) or [extend an order line](extensions.md).
