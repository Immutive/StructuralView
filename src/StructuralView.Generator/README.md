# Immutive.StructuralView.Generator

[日本語](README.ja.md) · [All guides](../../docs/README.md)

The `Immutive.StructuralView` package includes this C# source generator. Follow the [runnable order example](../../docs/package-usage.md) from declaring a model to comparing lines after reordering.

| Symptom | Check in this order |
|---|---|
| No `StructureFields` | Run `dotnet --version` from the model directory. Check SDK 10 or 11, C# 14 or later, the model's package reference and `[GenerateStructureSchema("orders")]`. Build that project and read the first `SVGEN` diagnostic. |
| Works only in the model project | Check the model's visibility, the project reference and both namespaces in [the two-project example](../../skills/structuralview/SKILL.md). |
| One property is missing | Check the public getter, ignored members and name collisions. On a positional record use `[property: StructureSchemaKey]` to target the property. |

<a id="select-a-unit-price-from-an-order"></a>

## Select a nested field by its C# name

1. Use C# 14 with .NET 10 or later. Add the package to the project declaring the model. If the model and consuming app are separate projects, [install the same version in both](../../skills/structuralview/SKILL.md).
2. Add `using Immutive.StructuralView;` and annotate `Order` with `[GenerateStructureSchema("orders")]`, as in the [order model](../../tests/OrderExample/Order.cs). Choose a stable schema ID so saved selections can be restored. Apply `[property: StructureSchemaKey]` to the line ID in the record.
3. Build the project to generate C# 14 static extension properties. Import the model's namespace with a `using` directive in the consuming code. The model does not need a `partial` declaration.

See the [complete order comparison](../../examples/OrderReview/Program.cs) for how these properties work together.

- `Order.StructureSchema` is the `StructureSchema<Order>` for reading and comparing orders. Call `Order.StructureSchema.Read(order)` to read one order as a `StructureTree`.
- `Order.StructureFields.Lines.ByKey(7).UnitPrice` selects the unit price of line 7, even when the line moves. For conditions, [filter using fields from the same list](../../docs/filters.md).

## Lists, dictionaries and sets

The [stock example](../../examples/OrderReview/Stock.cs) compares a price list, products and shipping eligibility.

- For a `Dictionary<string, decimal>` price list, select the price of product A with `Stock.StructureFields.Prices.ByKey("A")`. Select all codes in a `HashSet<string>` of eligible products with `Stock.StructureFields.Codes.All()`.
- For `Dictionary<string, Product>`, start with `var products = Stock.StructureFields.Products;`. Then `products.ByKey("A").Price` and `products.ByKey("A").Get(products.Price)` are equivalent. Dictionary matching uses the dictionary key even if `Product` has a `[StructureSchemaKey]` for use in lists.

You can also declare lists as `IReadOnlyCollection<T>`, dictionaries as `IReadOnlyDictionary<TKey, TValue>` and sets as `IReadOnlySet<T>`. Dictionary keys must be non-nullable scalars. Values may be scalars or non-nullable objects. Set elements must be scalars. Dictionaries and sets have no generated `ByIndex`. Choose an implementation that [exposes its key matching rules](../../docs/keys.md#check-key-presence-and-matching-rules).

## If a field is missing

Check for a public instance field or an instance property with a public getter. The generator skips indexers, static members and members marked `[StructureSchemaIgnore]`. A member excluded from the field list can still serve as the matching key.

- If `Order` or a base type has a member named `StructureFields` or `StructureSchema`, use `OrderStructure.Schema` and `OrderStructure.StructureFields` on the generated class. For a model itself named `StructureFields`, use `StructureFieldsStructure.Schema` and `StructureFieldsStructure.StructureFields`.
- For an `Order` nested in the type `Sales`, use `Sales.Order.StructureSchema`. If the same naming conflict occurs, use `Sales_OrderStructure.Schema`.
- If a type contains public fields `Count` and `get_Count`, the latter collides with the generated property's getter. It appears as `_get_Count` and retains its original member ID.

## Resolve diagnostics

| ID | Default severity | What to check |
|---|---|---|
| `SVGEN001` | Error | Choose a nonblank schema ID and an instance model as the root. Declare the model and its containing types as non-generic, `public` or `internal` types. Check for an existing type with the generated class name. |
| `SVGEN002` | Error | Check the [supported shapes](../../docs/generated-shapes.md). Place a list inside a root record. For an `object` member, declare a concrete type or apply `[StructureSchemaScalar]` to compare the whole value. |
| `SVGEN003` | Error | Make member IDs unique within each parent. Look for multiple keys, nullable key types, conflicting attributes or invalid [format and resource settings](../../docs/display-defaults.md). |
| `SVGEN004` | Information | On a record, `[field: StructureSchemaKey]` targets the private backing field. Use `[property: StructureSchemaKey]` to target the public property. |
| `SVGEN005` | Error | Check the signature of the validation rule and the names and types of its dependencies. |
| `SVGEN006` | Warning | A call directly after `Select`, `RestoreSelection` or `RestoreSelectionParts` requires a full schema. [Use the schema before selection](../../docs/selection.md#let-users-choose-fields-at-runtime). |

The generator never falls back to reflection automatically. You can explicitly [configure rules for an external model](../../docs/type-rules.md) or [build a schema by hand](../../docs/views.md). The [generator tests](../../tests/StructuralView.GeneratorTests/Program.cs) demonstrate supported declarations and common mistakes.
