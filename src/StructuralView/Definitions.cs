using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>公開メンバーまたは登録した取得関数からスキーマを作ります。</summary>
public static class StructureSchema
{
    /// <summary>公開メンバーを Reflection で読むスキーマを作成します。</summary>
    /// <remarks>保存した選択を復元する用途では同じ定義に同じ ID を指定します。</remarks>
    [RequiresUnreferencedCode("Reflection schemas require public member and attribute metadata.")]
    [RequiresDynamicCode("Reflection schemas construct generic execution plans at runtime.")]
    public static StructureSchema<T> From<T>(string id) => StructureSchema<T>.FromReflection(id);

    /// <summary>取得関数、グループ、繰り返しからスキーマを定義します。</summary>
    public static StructureSchema<T> Define<T>(string id, Action<StructureBuilder<T>> define)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(define);
        var context = new DefinitionContext(new object());
        var schema = E.FieldSchema<T>.Define(builder => define(new(builder, context)));
        return StructureSchema<T>.FromSchema(id, schema, context);
    }
}

/// <summary>入力からどの項目をどう読み、比較するかを定めた不変のスキーマです。</summary>
/// <remarks>定義と選択は入力を読みません。Read と Compare は新しい評価を開始し、CompareTrees は Read の評価を再利用します。</remarks>
public sealed partial class StructureSchema<T>
{
    private readonly DefinitionContext context;
    private readonly Lazy<E.FieldSchema<T>>? schema;
    private readonly Func<T, E.StructureNode> inspect;
    private readonly Func<T, T, E.Comparison> compare;
    private readonly Lazy<E.PresentationConfiguration>? defaultPresentation;

    internal E.FieldCatalog<T> Catalog { get; }
    internal E.PreparedFieldSelection<T>? PreparedSelection { get; }
    internal DefinitionContext Context => context;

    private StructureSchema(E.FieldCatalog<T> catalog, DefinitionContext context,
        Lazy<E.FieldSchema<T>>? schema, Func<T, E.StructureNode> inspect,
        Func<T, T, E.Comparison> compare, E.PreparedFieldSelection<T>? prepared = null,
        Lazy<E.PresentationConfiguration>? presentation = null)
    {
        Catalog = catalog;
        this.context = context;
        this.schema = schema;
        this.inspect = inspect;
        this.compare = compare;
        PreparedSelection = prepared;
        context.Attach(catalog);
        context.AttachOwner(this);
        defaultPresentation = presentation ?? (context.HasPresentationRules ? new(CreatePresentation) : null);
    }

    /// <summary>同じ定義を識別するためのスキーマ ID です。</summary>
    public string Id => Catalog.Id.Value;

    /// <summary>項目を選択したスキーマかどうかを返します。</summary>
    public bool IsSelected => PreparedSelection is not null;

    internal E.StructureNode InspectCore(T input) => inspect(input);
    internal E.Comparison CompareCore(T before, T after) => compare(before, after);
    internal E.PresentationConfiguration Presentation => defaultPresentation?.Value ?? E.PresentationConfiguration.Empty;
    private E.PresentationConfiguration CreatePresentation()
        => context.CreatePresentation(Catalog, E.PresentationConfiguration.Empty);

    [RequiresUnreferencedCode("Reflection schemas require public member and attribute metadata.")]
    [RequiresDynamicCode("Reflection schemas construct generic execution plans at runtime.")]
    internal static StructureSchema<T> FromReflection(string id)
    {
        var catalog = E.ReflectionSchema.CreateFieldCatalog<T>(new(id));
        return new(catalog, new(new object(), reflection: true),
            new(() => E.ReflectionSchema.CreateFieldSchema<T>()),
            catalog.InspectStructure, catalog.CompareStructure);
    }

    internal static StructureSchema<T> FromSchema(string id, E.FieldSchema<T> schema, DefinitionContext context)
    {
        var catalog = schema.CreateFieldCatalog(new(id));
        context.Attach(catalog);
        catalog = context.ConfigureCatalog(catalog);
        return new(catalog, context, new(() => schema), catalog.InspectStructure, catalog.CompareStructure);
    }

    internal StructureSchema<T> WithCatalog(E.FieldCatalog<T> catalog, DefinitionContext replacementContext)
    {
        RequireComplete();
        replacementContext.Attach(catalog);
        catalog = replacementContext.ConfigureCatalog(catalog, context);
        return new(catalog, replacementContext, schema, catalog.InspectStructure, catalog.CompareStructure);
    }

    internal E.FieldSchema<T> ReusableSchema()
    {
        RequireComplete();
        return schema?.Value ?? throw new NotSupportedException("This schema cannot be reused as an object definition.");
    }

    private void RequireComplete()
    {
        if (IsSelected)
            throw new InvalidOperationException("Use the complete schema to define or select fields.");
    }

    /// <summary>項目を追加した新しいスキーマを返します。元のスキーマと既存のハンドルは変わりません。</summary>
    public StructureSchema<T> Extend(Action<StructureBuilder<T>> define)
    {
        ArgumentNullException.ThrowIfNull(define);
        var original = ReusableSchema();
        var extendedContext = new DefinitionContext(context.Family, source: context);
        var extended = original.Extend(builder => define(new(builder, extendedContext)));
        return FromSchema(Id, extended, extendedContext);
    }

    /// <summary>項目と要素の選択条件を検証し、選択した範囲を読むスキーマを返します。</summary>
    public StructureSchema<T> Select(params StructureSelection<T>[] selections)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(selections);
        var bound = new E.FieldSelection[selections.Length];
        for (int i = 0; i < selections.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(selections[i]);
            bound[i] = selections[i].Bind(context);
        }
        return Selected(Catalog.PrepareView(bound));
    }

    private StructureSchema<T> Selected(E.PreparedFieldSelection<T> prepared)
        => new(Catalog, context, schema, prepared.InspectStructure, prepared.CompareStructure, prepared, defaultPresentation);

    /// <summary>メンバー ID の経路から、単一値の型付きハンドルを取得します。</summary>
    /// <remarks>表示名は指定しません。繰り返しの内側は GetRepeat と要素の Get を使います。</remarks>
    public StructureField<T, TValue> GetField<TValue>(params string[] memberIds)
    {
        var path = DefinitionPath.Members(memberIds);
        var field = context.Find(path);
        if (field.Kind != E.FieldKind.Scalar || field.ValueType != typeof(TValue))
            throw new ArgumentException($"Expected a scalar field of declared type {typeof(TValue)}.", nameof(memberIds));
        return new(context, path);
    }

    /// <summary>グループの型付きハンドルを取得します。</summary>
    [RequiresUnreferencedCode("Reflection schemas require public member and attribute metadata.")]
    [RequiresDynamicCode("Reflection schemas construct generic execution plans at runtime.")]
    public StructureGroup<T, TGroup> GetGroup<TGroup>(params string[] memberIds)
    {
        var path = DefinitionPath.Members(memberIds);
        if (context.Find(path).Kind != E.FieldKind.Group)
            throw new ArgumentException("Expected an object group.", nameof(memberIds));
        var declared = context.DeclaredType(path);
        if ((Nullable.GetUnderlyingType(declared) ?? declared) != typeof(TGroup))
            throw new ArgumentException($"Expected a group of declared type {typeof(TGroup)}.", nameof(memberIds));
        return new(new(context, path, [], context.ChildSchema<TGroup>(path, () => StructureSchema.From<TGroup>(Id + ":group"))));
    }

    /// <summary>繰り返しの型付きハンドルを取得します。</summary>
    [RequiresUnreferencedCode("Reflection schemas require public member and attribute metadata.")]
    [RequiresDynamicCode("Reflection schemas construct generic execution plans at runtime.")]
    public StructureRepeat<T, TElement> GetRepeat<TElement>(params string[] memberIds)
    {
        var path = DefinitionPath.Members(memberIds);
        var field = context.Find(path);
        if (field.Repetition?.ElementType != typeof(TElement))
            throw new ArgumentException($"Expected repeated elements of declared type {typeof(TElement)}.", nameof(memberIds));
        return new(context, path, [], context.ChildSchema<TElement>(path, () => StructureSchema.From<TElement>(Id + ":element")));
    }

    /// <summary>選択した項目と要素の選択条件を、版付きの JSON に保存します。</summary>
    /// <remarks>入力値、取得関数、条件関数、表示設定は保存しません。</remarks>
    public string SaveSelection()
    {
        var prepared = PreparedSelection ?? throw new InvalidOperationException("Select fields before saving a selection.");
        return JsonSerializer.Serialize(new StructureSelectionDocument("StructuralView.Selection", E.FieldSelectionSnapshot.CurrentVersion, Id, prepared.Export()),
            StructureSelectionJsonContext.Default.StructureSelectionDocument);
    }

    /// <summary>保存した選択を現在の定義と照合し、すべて有効な場合だけスキーマを返します。</summary>
    /// <remarks>
    /// 保存時と現在の繰り返しの種別、宣言されたキー規則 ID を検査します。
    /// 双方で規則 ID が未指定の場合、関数の意味は検査できません。
    /// 形式 1 の ByKey と All は元の規則を確認できないため、項目を選び直してください。
    /// </remarks>
    /// <exception cref="StructureSelectionRestoreException">保存データ全体または一つ以上の指定を復元できません。</exception>
    public StructureSchema<T> RestoreSelection(string json)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(json);
        StructureSelectionDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, StructureSelectionJsonContext.Default.StructureSelectionDocument);
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            throw new StructureSelectionRestoreException("The saved selection is not a valid selection document.", nameof(json), error);
        }
        if (document is null) throw new StructureSelectionRestoreException("The saved selection is null.", nameof(json));
        if (document.Format != "StructuralView.Selection" || document.Selection is null ||
            document.Version != document.Selection.Version || document.ViewId != Id)
            throw new StructureSelectionRestoreException("The selection format, version, or schema ID does not match.", nameof(json));
        try { return Selected(Catalog.Restore(document.Selection)); }
        catch (E.FieldSelectionRestoreException error)
        {
            throw new StructureSelectionRestoreException(error, nameof(json));
        }
    }

}

/// <summary>保存した選択の復元を妨げた不備です。</summary>
/// <param name="SelectionIndex">保存した指定の 0 始まりの位置です。設定全体の不備では null です。</param>
/// <param name="SchemaId">保存時の対象項目が属するスキーマの ID です。特定できない場合は null です。</param>
/// <param name="FieldId">保存時の対象項目の ID です。特定できない場合は null です。</param>
/// <param name="Message">表示用の説明です。プログラムでの識別には使用しません。</param>
public sealed record StructureSelectionError(int? SelectionIndex, string? SchemaId, string? FieldId, string Message);

/// <summary>保存した選択を復元できませんでした。有効な指定だけを返すことはありません。</summary>
public sealed class StructureSelectionRestoreException : ArgumentException
{
    internal StructureSelectionRestoreException(string message, string paramName, Exception? inner = null)
        : base(message, paramName, inner)
        => Errors = Array.AsReadOnly<StructureSelectionError>([new(null, null, null, message)]);

    internal StructureSelectionRestoreException(E.FieldSelectionRestoreException error, string paramName)
        : base("The saved selection could not be restored: " +
            string.Join("; ", error.Errors.Select(e => e.Message)), paramName, error)
        => Errors = Array.AsReadOnly(error.Errors.Select(e => new StructureSelectionError(
            e.SelectionIndex, e.Reference?.CatalogId.Value, e.Reference?.FieldId.Value, e.Message)).ToArray());

    /// <summary>設定全体の不備、または各指定で最初に見つかった不備を保存順に返します。</summary>
    public IReadOnlyList<StructureSelectionError> Errors { get; }
}

// 保存形式ではスキーマ ID を viewId として読み書きする。
internal sealed record StructureSelectionDocument(string Format, int Version, string ViewId,
    E.FieldSelectionSnapshot Selection);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(StructureSelectionDocument))]
internal partial class StructureSelectionJsonContext : JsonSerializerContext;

/// <summary>スキーマの一階層へ、型付きの項目を登録します。</summary>
/// <remarks>ビルダーは定義コールバックの中だけで使用できます。ID は同じ親の中で一意にします。</remarks>
public sealed partial class StructureBuilder<T>
{
    private readonly E.FieldSchema<T>.Builder builder;
    private readonly DefinitionContext context;
    internal DefinitionContext HandleContext { get; }
    private readonly DefinitionPath handlePrefix;
    internal StructureBuilder(E.FieldSchema<T>.Builder builder, DefinitionContext context,
        DefinitionContext? handleContext = null, DefinitionPath? handlePrefix = null)
    {
        this.builder = builder;
        this.context = context;
        HandleContext = handleContext ?? context;
        this.handlePrefix = handlePrefix ?? DefinitionPath.Members([]);
    }

    internal DefinitionPath HandlePath(string id) => handlePrefix.Concat(DefinitionPath.Members([id]));

    /// <summary>単一値を登録し、同じ値型の項目ハンドルを返します。</summary>
    /// <remarks>
    /// label は UI カルチャで項目名を返します。値にはまず format で数値・日付の書式を適用し、
    /// 結果が null なら valueLabel で UI カルチャに応じた表示名を取得します。
    /// いずれも表示時だけに呼び出し、値やキーの比較には使いません。
    /// </remarks>
    public StructureField<T, TValue> Scalar<TValue>(string id, Func<T, TValue> read,
        Func<CultureInfo, string?>? label = null, IEqualityComparer<TValue>? comparer = null,
        Func<TValue, CultureInfo, string?>? format = null, StructureFieldContract? contract = null,
        int? order = null, Func<TValue, CultureInfo, string?>? valueLabel = null)
    {
        builder.ConfiguredScalar(context.NewMember(id), read, label, comparer, format, contract?.ComparisonId, order, valueLabel);
        context.Register(id, typeof(TValue));
        context.RegisterScalar(id, comparer, format, contract);
        return new(HandleContext, HandlePath(id));
    }

    /// <summary>再利用可能なスキーマを、グループとして配置します。</summary>
    public StructureGroup<T, TGroup> Group<TGroup>(string id, Func<T, TGroup> read, StructureSchema<TGroup> schema,
        Func<CultureInfo, string?>? label = null, int? order = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        builder.Group(context.NewMember(id), read, schema.ReusableSchema(), label, order);
        context.Register(id, typeof(TGroup), schema, schema.Context);
        return new(new(HandleContext, HandlePath(id), [], schema));
    }

    /// <summary>値型のグループを配置します。null のときは子の値を評価しません。</summary>
    public StructureGroup<T, TGroup> Group<TGroup>(string id, Func<T, TGroup?> read, StructureSchema<TGroup> schema,
        Func<CultureInfo, string?>? label = null, int? order = null) where TGroup : struct
    {
        ArgumentNullException.ThrowIfNull(schema);
        builder.NullableGroup(context.NewMember(id), read, schema.ReusableSchema(), label, order);
        context.Register(id, typeof(TGroup?), schema, schema.Context);
        return new(new(HandleContext, HandlePath(id), [], schema));
    }

    /// <summary>要素を元の位置で照合する繰り返しを配置します。</summary>
    public StructureRepeat<T, TElement> Repeat<TElement>(string id, Func<T, IReadOnlyList<TElement>?> read,
        StructureSchema<TElement> element, Func<CultureInfo, string?>? label = null, int? order = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        builder.Repeat(context.NewMember(id), read, element.ReusableSchema(), label, order);
        context.Register(id, typeof(IReadOnlyList<TElement>), element, element.Context, repeated: true);
        return new(HandleContext, HandlePath(id), [], element);
    }

    /// <summary>要素を一意なキーで照合する繰り返しを配置します。</summary>
    public StructureRepeat<T, TElement> Repeat<TElement, TKey>(string id, Func<T, IReadOnlyList<TElement>?> read,
        Func<TElement, TKey> key, StructureSchema<TElement> element, IEqualityComparer<TKey>? comparer = null,
        string? policyId = null, Func<CultureInfo, string?>? label = null, int? order = null) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(element);
        builder.Repeat(context.NewMember(id), read, key, element.ReusableSchema(), comparer, policyId, label, order);
        context.Register(id, typeof(IReadOnlyList<TElement>), element, element.Context, repeated: true);
        return new(HandleContext, HandlePath(id), [], element);
    }

    /// <summary>子要素へ同じ定義を再帰的に適用します。</summary>
    public StructureRepeat<T, T> RepeatSelf<TKey>(string id, Func<T, IReadOnlyList<T>?> read, Func<T, TKey> key,
        IEqualityComparer<TKey>? comparer = null, string? policyId = null,
        Func<CultureInfo, string?>? label = null, int? order = null) where TKey : notnull
    {
        builder.RepeatSelf(context.NewMember(id), read, key, comparer, policyId, label, order);
        context.RegisterSelf(id, typeof(IReadOnlyList<T>));
        return new(HandleContext, HandlePath(id), [], () => context.Owner<T>());
    }
}
