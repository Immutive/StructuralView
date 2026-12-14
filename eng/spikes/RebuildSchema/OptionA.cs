using System.Text.Json;
using System.Text.Json.Serialization;
using Immutive.StructuralView;

sealed class OptionA(bool buggy = false)
{
    private sealed record Step(string Rule, int Argument);
    private sealed record Document(int Version, string Source, Step[] Steps, JsonElement Definition, JsonElement Selection);
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    private StructureSchema<Order> Build(string source, Step[] steps)
    {
        var schema = Orders.Source(source);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var step in steps)
        {
            if (step is not { Rule: "tax-v1" } || !used.Add(step.Rule))
                throw new InvalidDataException("Unknown or duplicate step.");
            schema = Orders.AddTax(schema, step.Argument, buggy);
        }
        return schema;
    }

    internal string Save(string source, int key, int percent)
    {
        Step[] steps = [new("tax-v1", percent)];
        var schema = Build(source, steps);
        var selection = schema.Select(Orders.SelectTax(schema, key)).SaveSelection();
        return JsonSerializer.Serialize(new Document(1, source, steps,
            JsonElement.Parse(schema.ExportStructure(Orders.TypeId).ToJson()), JsonElement.Parse(selection)), Json);
    }

    internal StructureSchema<Order> Restore(string json)
    {
        var saved = JsonSerializer.Deserialize<Document>(json, Json);
        if (saved is not { Version: 1 }) throw new InvalidDataException("Unsupported format.");
        var schema = Build(saved.Source, saved.Steps);
        var previous = StructureDefinitionSnapshot.FromJson(saved.Definition.GetRawText());
        if (previous.Compare(schema.ExportStructure(Orders.TypeId)).Count != 0)
            throw new InvalidDataException("Definition mismatch.");
        return schema.RestoreSelection(saved.Selection.GetRawText());
    }
}
