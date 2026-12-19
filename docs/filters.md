# Filter collection elements by a nested value

[日本語](filters.ja.md) · [All guides](README.md)

The current and previous lines have the same element type. The generated API keeps track of the list each condition belongs to. Replace `Program.cs` in [a console app that references the package](package-usage.md) with this example. It prints `5` for product A in the current lines, then `50` for the previous line with a price above 10.

```csharp
using Immutive.StructuralView;

var order = new Order([new(5, new("A")), new(8, new("B"))], [new(50, new("Z"))]);
var fields = Order.StructureFields;
var lines = fields.Lines;
var item = lines.Where(lines.Product.Code, code => code == "A").Price;

// Share the field definition here. Read the values from Previous.
// ここだけ共通の定義を使い、値は Previous から読みます。
StructureField<Line, int> price = lines.Price;
var previous = fields.Previous.Source.Where(price, value => value > 10).Get(price);
var selected = Order.StructureSchema.Select(item, previous);
foreach (var value in selected.Read(order).Values)
    Console.WriteLine(value.Value);

[GenerateStructureSchema("order")]
public sealed record Order(Line[] Lines, Line[] Previous);
public sealed record Line(int Price, Product Product);
public sealed record Product([property: StructureSchemaMemberId("sku")] string Code);
```

```text
5
50
```

The two prices are 5 and 50. The first request tests the product code and returns a different field, the price.

- Use `lines.Product.Code` to reach a field inside a group. The C# property keeps its name even when the member ID is `sku`. You can pass the same field to `WhereDisplayValue`.
- `lines.Where(fields.Previous.Price, value => value < 6)` fails to compile. When you apply the same condition to two lists, use each list's own field.
- To share a field definition intentionally, as with `price` above, access the `StructureRepeat<Order, Line>` through `Source`. The list whose `Source` you use supplies the values. A field from an incompatible definition is rejected at runtime.
- For a nested list, select the outer elements first. Then use the inner list's own fields to filter it. The condition type identifies the path to the list in the schema. It does not include the actual key or index you selected.

## Reading and comparing filtered values

`Read` returns the lines that match in one input. `Compare` compares matched lines when either side satisfies the condition. If a price falls from 50 to 5, you can still track that change with `value > 10`. The program above uses `Read` to filter two lists in a single order independently. See [how to compare two orders](selection.md#compare-an-order-you-already-read).

Run this second `Program.cs` on its own. Line 7 drops below 100. Reading the revised order alone finds no matches. Comparing by ID keeps the pair because the original price met the threshold.

```csharp
using Immutive.StructuralView;

var before = new Order([new(7, 120)]);
var after = new Order([new(7, 80)]);
var lines = Order.StructureFields.Lines;
var selected = Order.StructureSchema.Select(lines.Where(lines.Price, p => p >= 100).Price);
Console.WriteLine(selected.Read(before).Values.Count());
Console.WriteLine(selected.Read(after).Values.Count());
foreach (var change in selected.Compare(before, after).Changes)
    Console.WriteLine($"{change.Kind} {change.Before?.Value} -> {change.After?.Value}");

[GenerateStructureSchema("order")]
public record Order(Line[] Lines);
public record Line([property: StructureSchemaKey] int Id, int Price);
```

```text
1
0
Modified 120 -> 80
```

Both `Where` and `WhereDisplayValue` depend on functions. Calling `selected.SaveSelection()` throws `NotSupportedException`. To reuse a condition after a restart, save its parameters, such as the threshold, in your app and rebuild the condition. See [rebuilding a selection](restart.md).

The [cross-assembly compilation tests](../tests/StructuralView.GeneratorTests/ConditionContracts.cs) include valid and invalid conditions, recursive child lines and lists under different groups.

To [reuse a filter after a restart](restart.md), keep the threshold in your application and rebuild the predicate.
