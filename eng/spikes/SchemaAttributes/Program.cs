using System.Globalization;
using Immutive.StructuralView;
using Ordering;

var generated = Order.StructureSchema;
var price = Order.StructureFields.Lines.ByKey(7).UnitPrice;
var selection = generated.Select(price).SaveSelection();
var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "selection.json"));
var snapshot = StructureDefinitionSnapshot.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "definition.json")));
var before = new Order([new(7, 100m), new(8, 200m)]);
var after = new Order([new(8, 900m), new(7, 50m)]);
foreach (var schema in new[] { generated, StructureSchema.From<Order>("orders") })
{
    var field = schema.GetDescendants().Single(f => f.MemberId == "price");
    var ja = CultureInfo.GetCultureInfo("ja-JP");
    Console.WriteLine($"{field.SchemaId} {field.MemberId} {field.Id} {field.GetDisplayName(ja)}");
    Check(field.SchemaId == "orders" && field.Id == "auto:m:Lines/e/m:price" && field.GetDisplayName(ja) == "単価");
    Check(!schema.GetDescendants().Any(f => f.MemberId == "InternalCost"));
    Check(snapshot.Compare(schema.ExportStructure(t => t.Name)).Count == 0);
    var selected = schema.RestoreSelection(expected);
    Check(selection == expected && selected.SaveSelection() == expected);
    var change = selected.Compare(before, after).Changes.Single();
    Check(Equals(change.Before?.Value, 100m) && Equals(change.After?.Value, 50m));
    Console.WriteLine($"Saved selection -> {change.Path} {change.Before!.Value} -> {change.After!.Value}");
    Check(schema.Read(before).Values.Count() == 4);
}

static void Check(bool valid, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(valid))] string? condition = null)
{
    if (!valid) throw new Exception(condition);
}

namespace Ordering
{
    [GenerateStructureSchema("orders")]
    public sealed record Order(IReadOnlyList<Line> Lines);

    public sealed record Line(
        [property: StructureSchemaKey] int Id,
        [property: StructureSchemaMemberId("price"), StructureDisplayName("単価")] decimal UnitPrice)
    {
        [StructureSchemaIgnore] public decimal InternalCost => throw new Exception("Internal cost must not be read.");
    }
}
