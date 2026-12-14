using System.Text.Json;
using System.Text.Json.Serialization;
using Immutive.StructuralView;

// 案 B。登録済みのスキーマに型付きの拡張を順に適用する。注文アプリを参照しない。
sealed class SchemaStore<T>(Func<Type, string> typeId)
{
    internal sealed record Step(string Rule, JsonElement Argument);
    private sealed record Document(int Version, string Source, Step[] Steps, JsonElement Definition, JsonElement Selection);

    private readonly Dictionary<string, Func<StructureSchema<T>>> sources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<StructureSchema<T>, JsonElement, StructureSchema<T>>> extensions = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    internal void Source(string id, Func<StructureSchema<T>> create) => sources.Add(id, create);

    internal Func<TArg, Step> Register<TArg>(string id, Func<StructureSchema<T>, TArg, StructureSchema<T>> extend)
        where TArg : notnull
    {
        extensions.Add(id, (schema, data) => extend(schema, data.Deserialize<TArg>(Json)
            ?? throw new InvalidDataException("Missing argument.")));
        return value => new(id, JsonSerializer.SerializeToElement(value, Json));
    }

    private StructureSchema<T> Build(string source, Step[] steps)
    {
        if (!sources.TryGetValue(source, out var create)) throw new InvalidDataException("Unknown source.");
        var used = new HashSet<string>(StringComparer.Ordinal);
        var schema = create();
        foreach (var step in steps)
        {
            if (step is null || !extensions.TryGetValue(step.Rule, out var extend) || !used.Add(step.Rule))
                throw new InvalidDataException("Unknown or duplicate step.");
            schema = extend(schema, step.Argument);
        }
        return schema;
    }

    internal string Save(string source, Func<StructureSchema<T>, StructureSelection<T>[]> select, params Step[] steps)
    {
        var schema = Build(source, steps);
        var selection = schema.Select(select(schema)).SaveSelection();
        return JsonSerializer.Serialize(new Document(1, source, steps,
            JsonElement.Parse(schema.ExportStructure(typeId).ToJson()), JsonElement.Parse(selection)), Json);
    }

    internal StructureSchema<T> Restore(string json)
    {
        var saved = JsonSerializer.Deserialize<Document>(json, Json);
        if (saved is not { Version: 1 }) throw new InvalidDataException("Unsupported format.");
        var schema = Build(saved.Source, saved.Steps);
        var previous = StructureDefinitionSnapshot.FromJson(saved.Definition.GetRawText());
        if (previous.Compare(schema.ExportStructure(typeId)).Count != 0)
            throw new InvalidDataException("Definition mismatch.");
        return schema.RestoreSelection(saved.Selection.GetRawText());
    }
}
