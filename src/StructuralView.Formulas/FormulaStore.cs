using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Immutive.StructuralView.Formulas;

internal sealed record FormulaField(string Id, string Schema, string Field, string Type,
    StructureFieldContract? Contract)
{
    internal static FormulaField Describe(string id, StructureFieldInfo info)
        => new(id, info.SchemaId, info.Id, FormulaStore.TypeId(info.ValueType!), info.Contract);
}

// 実行時の型の情報や表示用の文言を付加せず、同じ順序で書き出す。
internal sealed record FormulaSignature(int FunctionsVersion, string Rounding, string Number, Rule Rule,
    string Schema, string[] Program, FormulaField[] Inputs)
{
    internal static StructureFieldContract Contract<TNumber>(Rule rule, string schema,
        Expression<TNumber> expression, FormulaField[] inputs) where TNumber : unmanaged, IFloatingPoint<TNumber>
    {
        var signature = new FormulaSignature(2, Expression<TNumber>.Rounding.ToString(), typeof(TNumber).Name,
            rule, schema, expression.Normalize(), inputs);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(signature, FormulaJson.Default.FormulaSignature);
        return new(rule.Unit, rule.Id + "/" + Convert.ToHexString(SHA256.HashData(bytes)));
    }
}

internal sealed record FormulaDocument(int Version, string RuleId, string Formula,
    JsonElement Definition, JsonElement Selection);

[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(FormulaSignature))]
[JsonSerializable(typeof(FormulaDocument))]
internal sealed partial class FormulaJson : JsonSerializerContext;

// 設定は登録された計算結果 1 項目に限る。保存した文字列から任意の型やメソッドを復元しない。
internal static class FormulaStore
{
    // 以前の検証用の版 1 は中点を偶数に丸める。新しい規則で自動的には読み直さない。
    private const int Version = 2;
    private const int MaxLength = 1_048_576;

    internal static string Save<T, TNumber>(BoundFormula<T, TNumber> bound)
        where TNumber : unmanaged, IFloatingPoint<TNumber>
    {
        var document = new FormulaDocument(Version, bound.Rule.Id, bound.StableText,
            JsonElement.Parse(bound.Schema.ExportStructure(TypeId).ToJson()),
            JsonElement.Parse(bound.Selected.SaveSelection()));
        var json = JsonSerializer.Serialize(document, FormulaJson.Default.FormulaDocument);
        RequireSize(json);
        return json;
    }

    internal static StructureSchema<T> Restore<T, TNumber>(string json,
        FormulaScope<T, TNumber> scope, Rule expected) where TNumber : unmanaged, IFloatingPoint<TNumber>
    {
        RequireSize(json);
        var document = JsonSerializer.Deserialize(json, FormulaJson.Default.FormulaDocument);
        if (document is not { Version: Version } || document.RuleId != expected.Id)
            throw new InvalidDataException("Unknown version or rule. Review the formula and rounding policy.");
        if (document.Definition.ValueKind != JsonValueKind.Object || document.Selection.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Missing definition or selection.");
        var bound = scope.Bind(document.Formula, expected);
        var saved = StructureDefinitionSnapshot.FromJson(document.Definition.GetRawText());
        if (saved.Compare(bound.Schema.ExportStructure(TypeId)).Count != 0)
            throw new InvalidDataException("Formula or schema has changed.");
        var restored = bound.Schema.RestoreSelection(document.Selection.GetRawText());
        if (restored.SaveSelection() != bound.Selected.SaveSelection())
            throw new InvalidDataException("Only the result field may be selected.");
        return restored;
    }

    private static void RequireSize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaxLength) throw new InvalidDataException("Document is too large.");
    }

    // Nullable<T>.FullName にはランタイムの版が含まれる。
    internal static string TypeId(Type type) => Nullable.GetUnderlyingType(type) is { } value
        ? TypeId(value) + "?" : type.FullName ?? type.Name;
}
