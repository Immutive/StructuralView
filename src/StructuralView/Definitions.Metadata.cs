using System.Globalization;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>入力値から独立した項目定義の種類です。</summary>
public enum StructureFieldKind
{
    /// <summary>単一値。</summary>
    Scalar,
    /// <summary>名前付きの子項目を持つグループ。</summary>
    Group,
    /// <summary>入力ごとに要素数が変わる繰り返し。</summary>
    Repeated
}

/// <summary>繰り返しの要素を照合する方法です。</summary>
public enum StructureRepeatKind
{
    /// <summary>要素を元の位置で照合する繰り返し。</summary>
    Sequence,
    /// <summary>要素をキーで照合し、順序も比較する繰り返し。</summary>
    KeyedSequence,
    /// <summary>辞書。</summary>
    Map,
    /// <summary>集合。</summary>
    Set
}

/// <summary>版をまたいだ意味の変更を監査するため、利用側が管理する識別子です。</summary>
/// <remarks>取得関数や比較関数の意味を自動推定しません。同じ意味には同じ識別子を使います。</remarks>
public sealed record StructureFieldContract
{
    /// <summary>単位、計算規則、比較規則、業務上の意味の識別子を指定します。</summary>
    public StructureFieldContract(string? unitId = null, string? calculationId = null,
        string? comparisonId = null, string? meaningId = null)
    {
        Validate(unitId); Validate(calculationId); Validate(comparisonId); Validate(meaningId);
        UnitId = unitId;
        CalculationId = calculationId;
        ComparisonId = comparisonId;
        MeaningId = meaningId;
    }
    /// <summary>単位の識別子です。</summary>
    public string? UnitId { get; }
    /// <summary>計算規則の識別子です。</summary>
    public string? CalculationId { get; }
    /// <summary>比較規則の識別子です。</summary>
    public string? ComparisonId { get; }
    /// <summary>業務上の意味の識別子です。</summary>
    public string? MeaningId { get; }
    internal StructureFieldContract WithComparison(string? id)
        => new(UnitId, CalculationId, id, MeaningId);
    private static void Validate(string? value)
    {
        if (value is not null) ArgumentException.ThrowIfNullOrWhiteSpace(value);
    }
}

/// <summary>入力を読まずに参照できる、ある配置における項目の情報です。</summary>
public sealed class StructureFieldInfo
{
    internal object Family { get; }
    internal object DefinitionIdentity { get; }
    internal E.FieldDefinition Inner { get; }
    // Root-first declaration snapshots, without a reference to the owning schema.
    internal E.FieldDefinition[] Ancestors { get; }
    internal StructureFieldInfo(object family, object definitionIdentity, E.FieldDefinition field,
        StructureFieldContract? contract, E.FieldDefinition[] ancestors)
        => (Family, DefinitionIdentity, Inner, Contract, Ancestors)
            = (family, definitionIdentity, field, contract, ancestors);

    /// <summary>この配置のスキーマ ID と項目 ID をまとめて保持します。</summary>
    public StructureFieldReference Reference => new(SchemaId, Id);
    /// <summary>この項目が属するスキーマの ID です。</summary>
    public string SchemaId => Inner.Reference.CatalogId.Value;
    /// <summary>この配置における安定した項目IDです。</summary>
    public string Id => Inner.Reference.FieldId.Value;
    /// <summary>宣言されたメンバーIDです。繰り返しの要素定義ではnullの場合があります。</summary>
    public string? MemberId => Inner.MemberId;
    /// <summary>単一値、グループ、繰り返しの区別です。</summary>
    public StructureFieldKind Kind => (StructureFieldKind)Inner.Kind;
    /// <summary>格納値の宣言型です。単一値以外はnullです。</summary>
    public Type? ValueType => Inner.ValueType;
    /// <summary>通常の値の型です。帳票値では格納型と異なります。</summary>
    public Type? BasicType => Inner.BasicType;
    /// <summary>基本型が対応する数値型またはそのnull許容型かどうかを返します。</summary>
    public bool IsNumeric => Inner.IsNumeric;
    /// <summary>辞書のキーや多次元配列の座標を表す項目かどうかを返します。</summary>
    public bool IsMapKey => Inner.IsMapKey;
    /// <summary>繰り返しの要素の宣言型です。</summary>
    public Type? ElementType => Inner.Repetition?.ElementType;
    /// <summary>繰り返しのキーの宣言型です。位置で照合する場合は null です。</summary>
    public Type? KeyType => Inner.Repetition?.KeyType;
    /// <summary>繰り返しの照合方法です。繰り返し以外はnullです。</summary>
    public StructureRepeatKind? Repetition => Inner.Repetition?.Kind switch
    {
        E.GroupKind.Sequence => StructureRepeatKind.Sequence,
        E.GroupKind.KeyedSequence => StructureRepeatKind.KeyedSequence,
        E.GroupKind.Map => StructureRepeatKind.Map,
        E.GroupKind.Set => StructureRepeatKind.Set,
        _ => null
    };
    /// <summary>利用側が宣言した意味の識別子です。</summary>
    public StructureFieldContract? Contract { get; }
    /// <summary>入力を読まずに、指定した言語の表示名を取得します。</summary>
    public string GetDisplayName(CultureInfo uiCulture)
    {
        ArgumentNullException.ThrowIfNull(uiCulture);
        return Inner.GetDisplayName(new(CultureInfo.InvariantCulture, uiCulture));
    }

    /// <summary>モデルに対応するメンバーのないルート、キー、要素に出力と同じ見出し設定を使います。</summary>
    public string GetDisplayName(CultureInfo uiCulture, StructureLabels labels)
    {
        ArgumentNullException.ThrowIfNull(uiCulture);
        ArgumentNullException.ThrowIfNull(labels);
        return Inner.GetDisplayName(new(CultureInfo.InvariantCulture, uiCulture), labels);
    }
}

public partial class StructureField<T, TValue>
{
    /// <summary>入力を読まずに項目の型、基本型、表示名、意味の識別子を取得します。</summary>
    public StructureFieldInfo Info => Context.Describe(Path);
}

internal sealed partial class DefinitionContext
{
    internal object MetadataIdentity => (Volatile.Read(ref lookup)
        ?? throw new InvalidOperationException("The schema is not complete.")).MetadataIdentity;

    internal StructureFieldInfo Describe(DefinitionPath path)
    {
        var source = Volatile.Read(ref lookup)
            ?? throw new InvalidOperationException("The schema is not complete.");
        var resolved = source.Resolve(path);
        var declarations = resolved.Declarations;
        return new(family, source.MetadataIdentity, resolved.Field, ContractAt(path, resolved.Field),
            declarations.Length <= 1 ? [] : declarations[..^1]);
    }
}

public sealed partial class StructureSchema<T>
{
    /// <summary>定義に再帰する経路が含まれるかどうかを返します。入力は読みません。</summary>
    public bool IsRecursive => Catalog.IsRecursive;

    /// <summary>指定した項目の直下を列挙します。省略時は最上位です。</summary>
    public IEnumerable<StructureFieldInfo> GetFields(StructureFieldInfo? parent = null)
    {
        ValidateMetadataParent(parent);
        return Catalog.GetChildren(parent?.Inner.Reference).Select(Describe);
    }

    /// <summary>指定した項目の子孫を親から順に列挙します。再帰する枝ではmaxDepthが必要です。</summary>
    public IEnumerable<StructureFieldInfo> GetDescendants(StructureFieldInfo? parent = null, int? maxDepth = null)
    {
        ValidateMetadataParent(parent);
        return Catalog.GetDescendants(parent?.Inner.Reference, maxDepth).Select(Describe);
    }

    /// <summary>項目の親を返します。最上位の項目ではnullです。</summary>
    public StructureFieldInfo? GetParent(StructureFieldInfo field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (ValidateMetadataParent(field))
        {
            // The immutable definition already supplied these declarations.
            // Copy only the ancestor prefix, so retaining the parent does not
            // also keep the descendant's declaration or its label alive.
            var ancestors = field.Ancestors;
            if (ancestors.Length == 0) return null;
            var knownParent = ancestors[^1];
            return new(context.Family, field.DefinitionIdentity, knownParent,
                context.ContractFor(knownParent), ancestors.Length == 1 ? [] : ancestors[..^1]);
        }
        return Catalog.GetParent(field.Inner.Reference) is { } parent ? Describe(parent) : null;
    }

    private StructureFieldInfo Describe(E.FieldDefinition field)
    {
        E.FieldDefinition[] ancestors = field.Parent is null ? [] : Catalog.GetAncestors(field.Reference).ToArray();
        Array.Reverse(ancestors);
        return new(context.Family, context.MetadataIdentity, field,
            context.ContractFor(field), ancestors);
    }

    // Only an exact immutable definition can use the existing snapshots.
    // Related branches still validate every ancestor declaration.
    private bool ValidateMetadataParent(StructureFieldInfo? parent)
    {
        if (parent is not null && ReferenceEquals(context.MetadataIdentity, parent.DefinitionIdentity)) return true;
        if (parent is not null && (!ReferenceEquals(context.Family, parent.Family) ||
            !Catalog.TryGetField(parent.Inner.Reference, out var field) || !parent.Inner.SameDeclaration(field)))
            throw new ArgumentException("The field belongs to a different schema.", nameof(parent));
        if (parent is not null)
            foreach (var ancestor in parent.Ancestors)
                if (!Catalog.TryGetField(ancestor.Reference, out var currentAncestor) || !ancestor.SameDeclaration(currentAncestor))
                    throw new ArgumentException("The parent comes from a different declaration at this path.", nameof(parent));
        return false;
    }

    /// <summary>特定の項目の値比較だけを変更します。要素のキーの照合方法は変更しません。</summary>
    /// <remarks>comparisonIdを省略した場合、この項目の比較規則の監査用IDは未宣言になります。
    /// 一括追加した項目は、共通の比較 ID が未宣言で、ここでも ID を省略する場合に限り変更できます。</remarks>
    public StructureSchema<T> WithComparer<TValue>(StructureField<T, TValue> field,
        IEqualityComparer<TValue> comparer, string? comparisonId = null)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(comparer);
        var declaration = field.Validate(context);
        context.RequireLocalContract(declaration, anonymousComparer: comparisonId is null);
        var changed = new DefinitionContext(context.Family, source: context);
        changed.SetComparer(field.Path, comparer, comparisonId, declaration.DeclaredContract);
        return WithCatalog(Catalog, changed);
    }

    /// <summary>特定の項目の表示書式を変更します。数値カルチャを受け取り、nullを返すと既定表示になります。</summary>
    public StructureSchema<T> WithFormat<TValue>(StructureField<T, TValue> field,
        Func<TValue, CultureInfo, string?> format)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(format);
        field.Validate(context);
        var changed = new DefinitionContext(context.Family, source: context);
        changed.SetFormat(field.Path, format);
        return WithCatalog(Catalog, changed);
    }

    /// <summary>項目の単位、計算規則などの監査用識別子を変更します。入力値と比較方法は変更しません。</summary>
    /// <remarks>比較 ID を省略すると、その配置で有効な比較 ID を保持します。ほかの ID は指定した契約で置き換えます。
    /// 一括追加した項目は、追加時の Scalar で全配置に共通の契約を指定してください。</remarks>
    public StructureSchema<T> WithContract<TValue>(StructureField<T, TValue> field, StructureFieldContract contract)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(contract);
        var declaration = field.Validate(context);
        context.RequireLocalContract(declaration);
        if (contract.ComparisonId is null && context.ContractAt(field.Path, declaration)?.ComparisonId is { } id)
            contract = contract.WithComparison(id);
        var changed = new DefinitionContext(context.Family, source: context);
        changed.SetContract<TValue>(field.Path, contract);
        return WithCatalog(Catalog, changed);
    }
}
