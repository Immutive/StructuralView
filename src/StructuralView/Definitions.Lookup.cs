using System.Diagnostics.CodeAnalysis;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>配置を特定するスキーマ ID と項目 ID の組。行の選択条件やスキーマ本体は保持しません。</summary>
public readonly record struct StructureFieldReference
{
    /// <summary>スキーマ ID と項目 ID は空白だけの文字列を指定できません。</summary>
    public StructureFieldReference(string schemaId, string fieldId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldId);
        SchemaId = schemaId;
        FieldId = fieldId;
    }

    /// <summary>項目を宣言したスキーマの ID です。</summary>
    public string SchemaId { get; }
    /// <summary>そのスキーマ内で一意な項目 ID です。</summary>
    public string FieldId { get; }
}

public sealed partial class StructureSchema<T>
{
    /// <summary>保存した項目参照の現在の定義を探します。未初期化の参照には false を返します。</summary>
    public bool TryGetField(StructureFieldReference reference, [NotNullWhen(true)] out StructureFieldInfo? field)
    {
        field = null;
        return reference.SchemaId is not null && TryGetField(reference.SchemaId, reference.FieldId, out field);
    }

    /// <summary>スキーマ ID と項目 ID の組で定義を探します。入力値は読みません。</summary>
    /// <remarks>追加した項目には、その項目の StructureFieldInfo.SchemaId を指定してください。</remarks>
    public bool TryGetField(string schemaId, string fieldId, [NotNullWhen(true)] out StructureFieldInfo? field)
    {
        Catalog.TryGetField(new E.FieldReference(new(schemaId), new(fieldId)), out var found);
        return TryDescribe(found, out field);
    }

    /// <summary>選択した範囲の変更から元の項目を取得します。並べ替えは繰り返しの定義を返します。</summary>
    /// <remarks>全体比較や別の定義による比較など、選択元を特定できない場合は false を返します。</remarks>
    public bool TryGetField(StructureChange change, [NotNullWhen(true)] out StructureFieldInfo? field)
    {
        ArgumentNullException.ThrowIfNull(change);
        Catalog.TryGetField(change.Inner, out var found);
        return TryDescribe(found, out field);
    }

    /// <summary>選択した範囲の表示項目から、表示名や表示順に依存せずに元の項目を取得します。</summary>
    /// <remarks>ルートや合成した見出しなど、選択元を特定できない場合は false を返します。</remarks>
    public bool TryGetField(StructureDisplayNode node, [NotNullWhen(true)] out StructureFieldInfo? field)
    {
        ArgumentNullException.ThrowIfNull(node);
        Catalog.TryGetField(node.Inner, out var found);
        return TryDescribe(found, out field);
    }

    private bool TryDescribe(E.FieldDefinition? found, [NotNullWhen(true)] out StructureFieldInfo? field)
    {
        field = found is null ? null : Describe(found);
        return field is not null;
    }

    /// <summary>指定した項目を含めず、直上の親から最上位の項目まで順に列挙します。</summary>
    public IEnumerable<StructureFieldInfo> GetAncestors(StructureFieldInfo field)
    {
        ArgumentNullException.ThrowIfNull(field);
        ValidateMetadataParent(field);
        return Parents();

        IEnumerable<StructureFieldInfo> Parents()
        {
            if (Catalog.GetParent(field.Inner.Reference) is not { } parent) yield break;
            // 最初の親を取得した後は、そこにある祖先の定義を使う。
            for (StructureFieldInfo? current = Describe(parent); current is not null; current = GetParent(current))
                yield return current;
        }
    }
}
