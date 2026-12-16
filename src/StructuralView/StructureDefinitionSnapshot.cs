using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>保存された項目定義の変更分類です。</summary>
public enum StructureDefinitionChangeKind
{
    /// <summary>項目が追加されました。</summary>
    Added,
    /// <summary>項目が削除されました。</summary>
    Removed,
    /// <summary>項目の構造、型または宣言した意味が変更されました。</summary>
    Modified
}

/// <summary>互換性を確認するための、入力値を含まない項目の契約です。</summary>
public sealed class StructureDefinitionField
{
    internal StructureDefinitionField(E.CatalogStructure.Field field, DefinitionSemanticContract? semantic)
    {
        ParentSchemaId = field.Parent?.CatalogId.Value;
        ParentId = field.Parent?.FieldId.Value;
        Kind = (StructureFieldKind)field.Kind;
        Repetition = field.RepetitionKind switch
        {
            E.GroupKind.Sequence => StructureRepeatKind.Sequence,
            E.GroupKind.KeyedSequence => StructureRepeatKind.KeyedSequence,
            E.GroupKind.Map => StructureRepeatKind.Map,
            E.GroupKind.Set => StructureRepeatKind.Set,
            _ => null
        };
        ValueTypeId = field.ValueTypeId;
        KeyTypeId = field.KeyTypeId;
        KeyPolicyId = field.KeyPolicyId;
        ArrayRank = field.ArrayRank;
        UnitId = field.UnitId;
        CalculationId = field.CalculationId;
        ComparisonId = semantic?.ComparisonId;
        MeaningId = semantic?.MeaningId;
    }
    /// <summary>親項目が属するスキーマの ID です。</summary>
    public string? ParentSchemaId { get; }
    /// <summary>親項目のIDです。最上位ではnullです。</summary>
    public string? ParentId { get; }
    /// <summary>項目の種類です。</summary>
    public StructureFieldKind Kind { get; }
    /// <summary>繰り返しの照合方法です。</summary>
    public StructureRepeatKind? Repetition { get; }
    /// <summary>利用側が指定した格納型の安定IDです。</summary>
    public string? ValueTypeId { get; }
    /// <summary>利用側が指定したキー型の安定IDです。</summary>
    public string? KeyTypeId { get; }
    /// <summary>キー照合に対して利用側が宣言した規則のID。未宣言の場合はnull。</summary>
    public string? KeyPolicyId { get; }
    /// <summary>多次元配列の場合の次元数です。</summary>
    public int? ArrayRank { get; }
    /// <summary>単位の識別子です。</summary>
    public string? UnitId { get; }
    /// <summary>計算規則の識別子です。</summary>
    public string? CalculationId { get; }
    /// <summary>比較規則の識別子です。</summary>
    public string? ComparisonId { get; }
    /// <summary>業務上の意味の識別子です。</summary>
    public string? MeaningId { get; }
}

/// <summary>同じ項目IDに対応する新旧の契約です。許容する変更は利用側で判断します。</summary>
public sealed class StructureDefinitionDifference
{
    internal StructureDefinitionDifference(E.FieldReference reference, E.CatalogStructure.Field? before,
        E.CatalogStructure.Field? after, DefinitionSemanticContract? beforeSemantic, DefinitionSemanticContract? afterSemantic)
    {
        SchemaId = reference.CatalogId.Value;
        FieldId = reference.FieldId.Value;
        Before = before is null ? null : new(before, beforeSemantic);
        After = after is null ? null : new(after, afterSemantic);
        Kind = before is null ? StructureDefinitionChangeKind.Added :
            after is null ? StructureDefinitionChangeKind.Removed : StructureDefinitionChangeKind.Modified;
    }
    /// <summary>項目が属するスキーマの ID です。</summary>
    public string SchemaId { get; }
    /// <summary>変更された項目のIDです。</summary>
    public string FieldId { get; }
    /// <summary>追加、削除、変更の分類です。</summary>
    public StructureDefinitionChangeKind Kind { get; }
    /// <summary>以前の契約です。追加ではnullです。</summary>
    public StructureDefinitionField? Before { get; }
    /// <summary>新しい契約です。削除ではnullです。</summary>
    public StructureDefinitionField? After { get; }
}

/// <summary>スキーマの構造と、明示した意味の識別子を保存した不変データです。</summary>
/// <remarks>入力値、Getter、表示関数、比較関数は保存しません。差分なしは関数の意味の同一性を証明しません。</remarks>
public sealed class StructureDefinitionSnapshot
{
    private readonly StructureDefinitionDocument document;
    private readonly Dictionary<E.FieldReference, DefinitionSemanticContract> semantics;

    private const int CurrentVersion = 2;

    internal StructureDefinitionSnapshot(E.CatalogStructure structure, ImmutableArray<DefinitionSemanticContract> contracts,
        int version = CurrentVersion)
    {
        ArgumentNullException.ThrowIfNull(structure);
        if (contracts.IsDefault) throw new ArgumentException("Missing semantic contracts.", nameof(contracts));
        semantics = [];
        foreach (var contract in contracts)
        {
            if (contract?.Reference is not { } reference || !semantics.TryAdd(reference, contract) ||
                structure.FindField(reference) is not { Kind: E.FieldKind.Scalar })
                throw new ArgumentException("Invalid semantic contract field.", nameof(contracts));
            ValidateText(contract.ComparisonId);
            ValidateText(contract.MeaningId);
            if (contract.ComparisonId is null && contract.MeaningId is null)
                throw new ArgumentException("An empty semantic contract is not required.", nameof(contracts));
        }
        if (version == 1 && structure.Sources.Any(s => s.Nodes.Any(n => n.KeyPolicyId is not null)))
            throw new ArgumentException("Key policy IDs require definition version 2.");
        document = new("StructuralView.Definition", version, structure, contracts);
    }

    /// <summary>保存形式の版です。</summary>
    public int Version => document.Version;
    /// <summary>起点となるスキーマの ID です。</summary>
    public string SchemaId => document.Structure.Root.Value;

    /// <summary>入力や関数を含まないJSONへ変換します。</summary>
    public string ToJson()
        => JsonSerializer.Serialize(document, StructureDefinitionJsonContext.Default.StructureDefinitionDocument);

    /// <summary>形式の版、参照、グラフと意味の識別子を検証して復元します。</summary>
    public static StructureDefinitionSnapshot FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        StructureDefinitionDocument saved;
        try
        {
            saved = JsonSerializer.Deserialize(json, StructureDefinitionJsonContext.Default.StructureDefinitionDocument)
                ?? throw new ArgumentException("The definition snapshot is null.", nameof(json));
        }
        catch (JsonException error)
        {
            throw new ArgumentException("The definition snapshot is not valid JSON data.", nameof(json), error);
        }
        if (saved.Format != "StructuralView.Definition" || saved.Version is not (1 or CurrentVersion) || saved.Structure is null)
            throw new ArgumentException("Unsupported definition snapshot format or version.", nameof(json));
        return new(saved.Structure, saved.Semantics, saved.Version);
    }

    /// <summary>同じスキーマ ID の新旧を照合し、追加・削除・親・型・単位・計算規則などの違いを返します。</summary>
    /// <remarks>
    /// 許容する変更は利用側で判断します。翻訳や表示書式の変更は含みません。
    /// 形式 1 のキー規則 ID は未指定として扱います。両側で未指定の場合、規則の違いは検出できません。
    /// </remarks>
    public IReadOnlyList<StructureDefinitionDifference> Compare(StructureDefinitionSnapshot after)
    {
        ArgumentNullException.ThrowIfNull(after);
        var result = new List<StructureDefinitionDifference>();
        var reported = new HashSet<E.FieldReference>();
        foreach (var difference in document.Structure.CompareStructure(after.document.Structure))
        {
            reported.Add(difference.Reference);
            // A placement uses its selectable ID, but the contract belongs to the declaration.
            var declaration = difference.Declaration ?? difference.Reference;
            result.Add(new(difference.Reference, difference.Before, difference.After,
                semantics.GetValueOrDefault(declaration), after.semantics.GetValueOrDefault(declaration)));
        }
        foreach (var reference in semantics.Keys.Union(after.semantics.Keys)
            .OrderBy(r => r.CatalogId.Value, StringComparer.Ordinal).ThenBy(r => r.FieldId.Value, StringComparer.Ordinal))
        {
            if (reported.Contains(reference)) continue;
            var beforeContract = semantics.GetValueOrDefault(reference);
            var afterContract = after.semantics.GetValueOrDefault(reference);
            if (beforeContract == afterContract) continue;
            result.Add(new(reference, document.Structure.FindField(reference), after.document.Structure.FindField(reference),
                beforeContract, afterContract));
        }
        return result.AsReadOnly();
    }

    private static void ValidateText(string? text)
    {
        if (text is null) return;
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        E.FieldSelectionSnapshot.RequireText(text);
    }
}

internal sealed record DefinitionSemanticContract(E.FieldReference Reference, string? ComparisonId, string? MeaningId);
internal sealed record StructureDefinitionDocument(string Format, int Version, E.CatalogStructure Structure,
    ImmutableArray<DefinitionSemanticContract> Semantics);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(StructureDefinitionDocument))]
internal partial class StructureDefinitionJsonContext : JsonSerializerContext;

public sealed partial class StructureSchema<T>
{
    /// <summary>入力を読まずに、構造と宣言した意味の識別子を保存します。</summary>
    /// <param name="typeId">CLR型ごとに一意で、版をまたいで維持する型IDを返す関数。</param>
    public StructureDefinitionSnapshot ExportStructure(Func<Type, string> typeId)
    {
        ArgumentNullException.ThrowIfNull(typeId);
        var contracts = context.Contracts().ToArray();
        var structural = contracts.Where(item => item.Contract.UnitId is not null || item.Contract.CalculationId is not null)
            .Select(item => new E.CatalogStructure.Contract(item.Reference, item.Contract.UnitId, item.Contract.CalculationId)).ToArray();
        var semantics = contracts.Where(item => item.Contract.ComparisonId is not null || item.Contract.MeaningId is not null)
            .Select(item => new DefinitionSemanticContract(item.Reference, item.Contract.ComparisonId, item.Contract.MeaningId)).ToImmutableArray();
        return new(Catalog.ExportStructure(typeId, structural), semantics);
    }
}
