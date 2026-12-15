using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Immutive.StructuralView;

// 実験用の閉じた設定。呼び出し側が選んだ規則で計算結果 1 項目だけを復元する。
static class FormulaStore
{
    private sealed record Document(int Version, string RuleId, string Formula,
        JsonElement Definition, JsonElement Selection);

    private static readonly JsonSerializerOptions Strict = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    internal static string Save<T, TNumber>(BoundFormula<T, TNumber> bound)
        where TNumber : unmanaged, IFloatingPoint<TNumber>
        => JsonSerializer.Serialize(new Document(1, bound.Rule.Id, bound.StableText,
            JsonElement.Parse(bound.Schema.ExportStructure(TypeId).ToJson()),
            JsonElement.Parse(bound.Selected.SaveSelection())), Strict);

    internal static StructureSchema<T> Restore<T, TNumber>(string json,
        FormulaScope<T, TNumber> scope, Rule expected, Evaluation mode = Evaluation.SeparateRead)
        where TNumber : unmanaged, IFloatingPoint<TNumber>
    {
        if (json.Length > 1_048_576) throw new InvalidDataException("Document is too large.");
        var doc = JsonSerializer.Deserialize<Document>(json, Strict);
        if (doc is not { Version: 1 } || doc.RuleId != expected.Id)
            throw new InvalidDataException("Unknown version or rule.");
        if (doc.Definition.ValueKind != JsonValueKind.Object || doc.Selection.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Missing definition or selection.");
        var bound = scope.Bind(doc.Formula, expected, mode: mode);
        var saved = StructureDefinitionSnapshot.FromJson(doc.Definition.GetRawText());
        if (saved.Compare(bound.Schema.ExportStructure(TypeId)).Count != 0)
            throw new InvalidDataException("Formula or schema has changed.");
        var restored = bound.Schema.RestoreSelection(doc.Selection.GetRawText());
        if (restored.SaveSelection() != bound.Selected.SaveSelection())
            throw new InvalidDataException("Only the result field may be selected.");
        return restored;
    }

    private static string TypeId(Type type) => type.FullName ?? type.Name;
}
