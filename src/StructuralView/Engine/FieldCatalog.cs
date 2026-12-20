using System.Diagnostics.CodeAnalysis;

namespace Immutive.StructuralView.Engine;

/// <summary>論理項目の構造上の役割です。</summary>
internal enum FieldKind
{
    /// <summary>単一値です。</summary>
    Scalar,
    /// <summary>名前付きメンバーのまとまりです。</summary>
    Group,
    /// <summary>コレクションの繰り返しです。</summary>
    Repeated
}

/// <summary>入力値なしで参照できる繰り返し項目の実効定義です。</summary>
internal sealed class FieldRepetition
{
    internal FieldRepetition(CatalogKind kind, Type elementType, Type? keyType, string? keyPolicyId)
    {
        CatalogKind = kind;
        Kind = kind switch
        {
            CatalogKind.Sequence => GroupKind.Sequence,
            CatalogKind.KeyedSequence => GroupKind.KeyedSequence,
            CatalogKind.Map => GroupKind.Map,
            CatalogKind.Set => GroupKind.Set,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        ElementType = elementType;
        KeyType = keyType;
        KeyPolicyId = keyPolicyId;
    }

    /// <summary>実効スキーマの繰り返しの種類です。</summary>
    public GroupKind Kind { get; }
    internal CatalogKind CatalogKind { get; }

    /// <summary>要素の宣言型です。辞書では値の型です。</summary>
    public Type ElementType { get; }

    /// <summary>照合キーの宣言型です。位置で照合する繰り返しでは null、集合では要素型です。</summary>
    public Type? KeyType { get; }
    internal string? KeyPolicyId { get; }
}

/// <summary>入力値や出現位置に依存しない論理項目の定義です。</summary>
internal sealed class FieldDefinition
{
    private readonly PathSegment.Member? member;
    private readonly bool mapKey;

    internal FieldDefinition(FieldReference reference, FieldReference? parent, FieldKind kind,
        Type? valueType, PathSegment.Member? member, bool mapKey, FieldRepetition? repetition,
        CatalogVariantDescriptor? variant = null, StructureFieldContract? declaredContract = null)
    {
        Reference = reference;
        Parent = parent;
        Kind = kind;
        ValueType = valueType;
        Variant = variant;
        Repetition = repetition;
        this.member = member;
        this.mapKey = mapKey;
        DeclaredContract = member?.DeclaredContract ?? declaredContract;
    }

    internal bool IsMapKey => mapKey;
    internal string? MemberId => member?.Id;
    internal PathSegment.Member? Member => member;
    internal StructureFieldContract? DeclaredContract { get; }

    internal bool SameDeclaration(FieldDefinition other)
    {
        if (Kind != other.Kind || ValueType != other.ValueType) return false;
        if (ReferenceEquals(member, other.member)) return true;
        // Two WithKey branches can use different selectors with the same key type.
        // Both can accept the original handle, but not each other's bound keys.
        if (member?.KeySource is not null && other.member?.KeySource is not null) return false;
        var left = member?.KeySource ?? member;
        var right = other.member?.KeySource ?? other.member;
        if (ReferenceEquals(left, right)) return true;
        // Reflection may bind the same CLR member in independent parent plans.
        return left?.DeclaringType is { } declaring && right?.DeclaringType == declaring &&
            right.OriginalName == left.OriginalName && right.Id == left.Id;
    }

    internal FieldDefinition QualifyAddition(CatalogAddition placement)
        => ReferenceEquals(member, placement.Member)
            ? new(placement.Reference(Reference), Parent, Kind, ValueType, member, mapKey, Repetition, Variant, DeclaredContract)
            : this;

    internal FieldDefinition Under(FieldReference parent)
        => Parent is null ? new(Reference, parent, Kind, ValueType, member, mapKey, Repetition, Variant, DeclaredContract) : this;

    internal CatalogVariantDescriptor? Variant { get; }

    internal FieldDefinition WithVariant(CatalogVariantDescriptor variant)
        => new(Reference, Parent, Kind, ValueType, member, mapKey, Repetition, variant, DeclaredContract);

    /// <summary>この定義の完全修飾参照です。</summary>
    public FieldReference Reference { get; }

    /// <summary>直上の定義の参照です。最上位では null です。</summary>
    public FieldReference? Parent { get; }

    /// <summary>定義の種別です。</summary>
    public FieldKind Kind { get; }

    /// <summary>単一値の宣言型です。グループと繰り返しでは null です。</summary>
    public Type? ValueType { get; }

    /// <summary>書式設定に使う基本型です。通常は ValueType と同じで、単一値以外では null です。</summary>
    public Type? BasicType => Variant?.BasicType ?? ValueType;

    /// <summary>基本型が組み込みの数値型またはその Nullable 型かを示します。列挙型は含みません。</summary>
    public bool IsNumeric => BasicType is { } type && CatalogNumericType.IsNumeric(type);

    /// <summary>繰り返しの要素型とキーの定義です。単一値や通常のグループでは null です。</summary>
    public FieldRepetition? Repetition { get; }

    /// <summary>指定した UI カルチャで既定の表示名を取得します。</summary>
    public string GetDisplayName(PresentationContext context, StructureLabels? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (member is not null) return member.GetDisplayName(context);
        var labels = context.UICulture.TwoLetterISOLanguageName == "ja" ? Japanese.Value : English;
        var fallback = Parent is null ? labels.Root : mapKey ? labels.Key : labels.Item;
        if (overrides is null) return fallback;
        var name = Parent is null ? nameof(labels.Root) : mapKey ? nameof(labels.Key) : nameof(labels.Item);
        var text = (Parent is null ? overrides.Root : mapKey ? overrides.Key : overrides.Item)
            ?? overrides.ResourceResolver?.Invoke("RenderLabels." + name, context.UICulture) ?? fallback;
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        return text;
    }

    private static readonly RenderLabelSet English = RenderLabelSet.FromCulture(System.Globalization.CultureInfo.InvariantCulture);
    private static readonly Lazy<RenderLabelSet> Japanese = new(() =>
        RenderLabelSet.FromCulture(System.Globalization.CultureInfo.GetCultureInfo("ja")));
}

/// <summary>入力値を読まずにたどれる論理項目の定義です。</summary>
/// <typeparam name="TSource">入力ルートの宣言型。</typeparam>
internal sealed partial class FieldCatalog<TSource>
{
    private readonly Dictionary<FieldReference, FieldDefinition>? index;
    private readonly Dictionary<CatalogId, string>? namespaces;
    private readonly CatalogPlan<TSource>? plan;
    private Dictionary<CatalogId, string> Prefixes => namespaces ?? throw new InvalidOperationException("Select paths first.");
    internal CatalogPlan<TSource> Plan => plan ?? throw new InvalidOperationException("Select paths first.");

    internal FieldCatalog(CatalogId id, Func<CatalogMetadata, CatalogPlan<TSource>> build)
    {
        ArgumentNullException.ThrowIfNull(id);
        Id = id;
        var metadata = new CatalogMetadata(id);
        var plan = build(metadata);
        var graph = metadata.Graph ?? throw new InvalidOperationException("Expected a complete catalog graph.");
        var source = new DefinitionSource(id, graph);
        structure = source;
        var evaluate = plan.Evaluator;
        var shared = new CatalogIndex(graph.ReachesCycle, graph.Find, graph.Children);
        declaration = new(shared, Compile, evaluate);

        FieldCatalog<TSource> Compile(HashSet<FieldReference> paths)
        {
            var selected = new CatalogMetadata(id);
            var compiled = CatalogPlan<TSource>.Compile(graph.Select(paths), evaluate, selected);
            return new(id, selected.Fields.AsReadOnly(), new() { [id] = "" }, compiled, source);
        }
    }

    internal FieldCatalog(FieldCatalog<TSource> template)
    {
        Id = template.Id;
        recipe = template.recipe;
        mapToSource = template.mapToSource;
        structure = template.structure;
        Fields = template.Fields;
        index = template.index;
        namespaces = template.namespaces;
        if (template.declaration is { } shared) declaration = shared.NewOwner();
        else plan = new(template.Plan);
    }

    private FieldCatalog(CatalogId id, IReadOnlyList<FieldDefinition> fields,
        Dictionary<CatalogId, string> prefixes, CatalogPlan<TSource> plan, DefinitionSource structure)
    {
        Id = id;
        Fields = fields;
        index = fields.ToDictionary(f => f.Reference);
        namespaces = prefixes;
        this.plan = plan;
        this.structure = structure;
    }

    internal string Resolve(FieldReference reference)
        => Prefixes[reference.CatalogId] + reference.FieldId.Value;

    // Full evaluation does not enumerate the definition graph. The evaluator
    // retains typed elements, lazy getters and the original input's recursion guard.
    internal StructureNode InspectStructure(TSource input)
        => declaration is { } complete ? complete.Inspect(input) : Plan.InspectStructure(input);

    internal Comparison CompareStructure(TSource before, TSource after)
    {
        bool shared = !typeof(TSource).IsValueType && ReferenceEquals(before, after);
        var left = Defer(before);
        return new(left, shared ? left : Defer(after), shared);
    }

    // 相手の入力を同じクロージャーに含めない。片側だけを未評価で保持する場合もある。
    private Func<StructureNode> Defer(TSource input) => () => InspectStructure(input);

    /// <summary>別の入力型からこのカタログの値を取得します。変換は入力の評価時に行います。</summary>
    /// <typeparam name="TInput">変換前の入力ルートの宣言型。</typeparam>
    public FieldCatalog<TInput> MapSource<TInput>(Func<TInput, TSource> map)
    {
        var mapped = Then<TInput>(declaration is null ? new(Id, Fields, Prefixes, Plan.MapSource(map), structure) : MapDeclaration(map),
            c => c.MapSource(map));
        mapped.mapToSource = input => ReadSource(map((TInput)input)!);
        return mapped;
    }

    /// <summary>オブジェクトのルートに別の名前空間の項目を追加したカタログを返します。</summary>
    /// <typeparam name="TView">追加する項目の入力型。</typeparam>
    /// <remarks>既存項目のパスは変わりません。追加項目には拡張の名前空間を示す親が付きます。</remarks>
    public FieldCatalog<TSource> Extend<TView>(FieldCatalog<TView> extension, Func<TSource, TView> map)
        => Then(MountRoot(extension, map), c => c.Extend(extension, map));

    private FieldCatalog<TSource> MountRoot<TView>(FieldCatalog<TView> extension, Func<TSource, TView> map)
    {
        ArgumentNullException.ThrowIfNull(extension);
        if (declaration is not null || extension.declaration is not null)
            return ExtendDeclaration(null, extension, (a, b) => a.Extend(b, map));
        var (original, combined) = Qualify(extension);
        var mounted = original.MountGroup("auto:", extension.Id.Value, extension.Plan.MapSource(map));
        return new(Id, Array.AsReadOnly(Fields.Concat(extension.Fields).ToArray()), combined, mounted,
            structure.Attach(extension.structure, null));
    }

    // A namespace placement beneath a non-repeated group uses the root input.
    // The existing group controls null propagation and mapper evaluation.
    internal FieldCatalog<TSource> ExtendGroupCatalog(FieldReference parent, FieldCatalog<TSource> extension)
        => Then(MountGroupCatalog(parent, extension), c => c.ExtendGroupCatalog(parent, extension));

    private FieldCatalog<TSource> MountGroupCatalog(FieldReference parent, FieldCatalog<TSource> extension)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(extension);
        if (!TryGetField(parent, out var group) || group.Kind != FieldKind.Group ||
            GetAncestors(parent).Any(f => f.Repetition is not null))
            throw new ArgumentException("Expected a non-repeated object group.", nameof(parent));
        if (declaration is not null || extension.declaration is not null)
            return ExtendDeclaration(parent, extension, (a, b) => a.ExtendGroupCatalog(parent, b), group: true);
        var (original, combined) = Qualify(extension);
        var mounted = original.MountGroup(combined[parent.CatalogId] + parent.FieldId.Value,
            extension.Id.Value, extension.Plan);
        return new(Id, Array.AsReadOnly(Fields.Concat(extension.Fields.Select(f => f.Under(parent))).ToArray()),
            combined, mounted, structure.Attach(extension.structure, parent));
    }

    /// <summary>繰り返しの各オブジェクト要素に、元の照合方法を保ったまま計算項目を追加します。</summary>
    /// <typeparam name="TElement">繰り返しの要素の宣言型。辞書では値の型。</typeparam>
    /// <typeparam name="TView">追加する項目を持つ型。</typeparam>
    /// <remarks>要素の変換は追加項目が必要になったときに行い、同じ入力の評価内で共有します。</remarks>
    public FieldCatalog<TSource> Extend<TElement, TView>(FieldReference scope,
        FieldCatalog<TView> extension, Func<TElement, TView> map)
        => Then(MountElements(scope, extension, map), c => c.Extend(scope, extension, map));

    private FieldCatalog<TSource> MountElements<TElement, TView>(FieldReference scope,
        FieldCatalog<TView> extension, Func<TElement, TView> map)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (!TryGetField(scope, out var field) || field.Repetition?.ElementType != typeof(TElement))
            throw new ArgumentException("Incompatible element scope.", nameof(scope));
        ArgumentNullException.ThrowIfNull(extension);
        if (declaration is not null || extension.declaration is not null)
            return ExtendDeclaration(scope, extension, (a, b) => a.Extend(scope, b, map));
        var parent = Fields.SingleOrDefault(f => f.Parent == scope && f.Kind == FieldKind.Group)
            ?? throw new ArgumentException("Element must be an object.", nameof(scope));
        var (original, combined) = Qualify(extension);
        var mounted = original.MountElement(combined[scope.CatalogId] + scope.FieldId.Value,
            extension.Id.Value, extension.Plan.MapSource(map));
        var extra = extension.Fields.Select(f => f.Under(parent.Reference));
        return new(Id, Array.AsReadOnly(Fields.Concat(extra).ToArray()), combined, mounted,
            structure.Attach(extension.structure, parent.Reference));
    }

    /// <summary>繰り返しの内側にないグループの直下へ、別の名前空間の項目を追加します。</summary>
    /// <param name="parent">既存のグループの参照。追加項目は実行時もこのグループの直下に配置されます。</param>
    /// <param name="id">他の構成カタログと重複しない識別子です。</param>
    /// <param name="define">追加項目を一度に定義します。最上位の Getter は入力ルートを受け取り、親が null なら呼ばれません。</param>
    public FieldCatalog<TSource> Extend(FieldReference parent, CatalogId id, Action<Builder> define)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (!TryGetField(parent, out var group) || group.Kind != FieldKind.Group ||
            GetAncestors(parent).Any(f => f.Repetition is not null))
            throw new ArgumentException("Expected a non-repeated object group.", nameof(parent));

        var extension = Define(id, define);
        var added = extension.GetChildren().ToArray();
        if (added.Length == 0) throw new ArgumentException("Expected at least one field.", nameof(define));

        // Check even siblings that would disappear when reducing to selected paths.
        var occupied = GetChildren(parent).Where(f => f.Reference.CatalogId == parent.CatalogId)
            .Select(f => f.MemberId).ToHashSet(StringComparer.Ordinal);
        if (added.Any(f => occupied.Contains(CatalogPlan<TSource>.DirectMember(f.Reference))))
            throw new ArgumentException("Occupied direct field placement.", nameof(define));
        return Mount(parent, extension);
    }

    private FieldCatalog<TSource> Mount(FieldReference parent, FieldCatalog<TSource> extension)
        => Then(declaration is null && extension.declaration is null ? AttachFields(parent, extension)
            : ExtendDeclaration(parent, extension, (a, b) => a.AttachFields(parent, b), direct: true),
            c => c.Mount(parent, extension));

    private FieldCatalog<TSource> AttachFields(FieldReference parent, FieldCatalog<TSource> extension)
    {
        var (original, combined) = Qualify(extension);
        var children = extension.GetChildren().Select(f => f.Reference.FieldId.Value).ToArray();
        var mounted = original.MountDirectFields(combined[parent.CatalogId] + parent.FieldId.Value,
            extension.Id.Value, extension.Plan, children);
        var extra = extension.Fields.Select(f => f.Under(parent));
        return new(Id, Array.AsReadOnly(Fields.Concat(extra).ToArray()), combined, mounted,
            structure.Attach(extension.structure, parent));
    }

    private (CatalogPlan<TSource>, Dictionary<CatalogId, string>) Qualify<TView>(FieldCatalog<TView> extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        var combined = new Dictionary<CatalogId, string>(Prefixes);
        var prefix = CatalogPlan<TSource>.NamespacePrefix(extension.Id);
        foreach (var (id, suffix) in extension.Prefixes)
            if (!combined.TryAdd(id, prefix + suffix))
                throw new ArgumentException("Duplicate catalog namespace: " + id.Value, nameof(extension));

        // Qualify the original IDs once, including repeat scopes. An explicit local ID may
        // look exactly like an encoded extension ID. Its physical member path stays unchanged.
        var original = Plan;
        if (Prefixes.Count == 1)
        {
            combined[Id] = CatalogPlan<TSource>.NamespacePrefix(Id);
            original = original.BindIds(Fields.ToDictionary(f => f.Reference.FieldId.Value,
                f => CatalogPlan<TSource>.Qualify(f.Reference), StringComparer.Ordinal));
        }
        return (original, combined);
    }

    /// <summary>カタログの名前空間です。</summary>
    public CatalogId Id { get; }

    // Only compiled finite selections store a flat list. Complete declarations
    // use the graph for both small and recursive schemas.
    private IReadOnlyList<FieldDefinition> Fields { get; } = [];

    /// <summary>項目定義をたどると再帰する経路があるかを返します。実データは読みません。</summary>
    public bool IsRecursive => ReachesCycle(null);

    private bool ReachesCycle(FieldReference? item) => declaration?.Index.ReachesCycle(item) == true;

    private FieldDefinition RequireField(FieldReference item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return TryGetField(item, out var field) ? field : throw new ArgumentException("Unknown field.", nameof(item));
    }

    /// <summary>直上の定義を返します。最上位では null を返します。</summary>
    /// <exception cref="ArgumentException">指定した項目はこのカタログにありません。</exception>
    public FieldDefinition? GetParent(FieldReference item)
        => RequireField(item).Parent is { } parent ? RequireField(parent) : null;

    /// <summary>指定した項目を含めず、直上の親から最上位まで順に遅延列挙します。</summary>
    /// <exception cref="ArgumentException">指定した項目はこのカタログにありません。</exception>
    public IEnumerable<FieldDefinition> GetAncestors(FieldReference item)
        => Ancestors(RequireField(item));

    private IEnumerable<FieldDefinition> Ancestors(FieldDefinition current)
    {
        while (current.Parent is { } parent)
        {
            current = RequireField(parent);
            yield return current;
        }
    }

    /// <summary>開始点を含めず、その子孫を親先行の深さ優先順で遅延列挙します。</summary>
    /// <param name="parent">開始点の参照。省略または null なら最上位の定義からたどります。</param>
    /// <param name="maxDepth">開始点の直下を 1 とする最大の深さ。0 なら空。省略時は配下の全件。</param>
    /// <exception cref="ArgumentException">指定した開始点はこのカタログにありません。</exception>
    /// <exception cref="InvalidOperationException">再帰する経路を含む枝で深さを省略しました。</exception>
    /// <exception cref="ArgumentOutOfRangeException">深さが負です。</exception>
    public IEnumerable<FieldDefinition> GetDescendants(FieldReference? parent = null, int? maxDepth = null)
    {
        ValidateParent(parent);
        if (maxDepth < 0) throw new ArgumentOutOfRangeException(nameof(maxDepth));
        if (maxDepth is null && ReachesCycle(parent))
            throw new InvalidOperationException("Specify maxDepth for a recursive subtree.");
        return maxDepth switch
        {
            0 => [],
            1 => Children(parent),
            _ => Traverse(parent, maxDepth ?? int.MaxValue)
        };
    }

    // Iterative traversal keeps the call stack bounded even for a deep schema.
    private IEnumerable<FieldDefinition> Traverse(FieldReference? parent, int limit)
    {
        var stack = new Stack<IEnumerator<FieldDefinition>>();
        stack.Push(Children(parent).GetEnumerator());
        try
        {
            while (stack.TryPeek(out var siblings))
            {
                if (!siblings.MoveNext())
                {
                    stack.Pop().Dispose();
                    continue;
                }
                var field = siblings.Current;
                yield return field;
                if (field.Kind != FieldKind.Scalar && stack.Count < limit)
                    stack.Push(Children(field.Reference).GetEnumerator());
            }
        }
        finally
        {
            while (stack.TryPop(out var remaining)) remaining.Dispose();
        }
    }

    /// <summary>指定した定義の直下だけを返します。入力値は読みません。</summary>
    /// <param name="parent">親の参照。省略または null なら最上位の定義を返します。</param>
    /// <exception cref="ArgumentException">このカタログに親の定義がありません。</exception>
    public IEnumerable<FieldDefinition> GetChildren(FieldReference? parent = null)
    {
        ValidateParent(parent);
        return Children(parent);
    }

    private void ValidateParent(FieldReference? parent)
    {
        if (parent is not null && !TryGetField(parent, out _))
            throw new ArgumentException("Unknown parent field.", nameof(parent));
    }

    private IEnumerable<FieldDefinition> Children(FieldReference? parent)
        => declaration?.Index.Children(parent) ?? Fields.Where(field => field.Parent == parent);

    /// <summary>選択対象、繰り返しの順序と型、指定の重複を入力値を読まずに確認します。</summary>
    /// <remarks>再帰する定義も参照できますが、実データの検査上限を超える経路は選択できません。
    /// 入力のキー比較規則に依存する重複は実際の値の取得時に判定します。</remarks>
    public PreparedFieldSelection<TSource> Prepare(params FieldSelection[] selections)
        => new(declaration is null ? this : ForSelection(selections), selections);

    /// <summary>保存順を維持し、入力を読まずに全項目を検証して選択を復元します。</summary>
    /// <exception cref="FieldSelectionRestoreException">検査の深さの上限を超えるなど、
    /// 設定全体または一つ以上の項目を復元できません。</exception>
    public PreparedFieldSelection<TSource> Restore(FieldSelectionSnapshot snapshot)
        => PreparedFieldSelection<TSource>.Restore(declaration is null ? this : ForRestore(snapshot), snapshot);

    /// <summary>完全修飾参照に一致する定義を探します。未知の参照では false を返します。</summary>
    // Preserve target-typed new(catalogId, fieldId) when lookup by projected node or
    // change is also available. Typed arguments still select their own overload.
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public bool TryGetField(FieldReference reference, [NotNullWhen(true)] out FieldDefinition? field)
    {
        if (index is not null) return index.TryGetValue(reference, out field);
        ArgumentNullException.ThrowIfNull(reference);
        field = declaration!.Index.Find(reference);
        return field is not null;
    }
}

internal sealed class CatalogMetadata(CatalogId id)
{
    internal CatalogId Id => id;
    internal SharedCatalogGraph? Graph { get; set; }
    internal List<FieldDefinition> Fields { get; } = [];

    internal FieldReference Add(string localId, FieldReference? parent, FieldKind kind,
        Type? valueType, PathSegment.Member? member, bool mapKey = false, FieldRepetition? repetition = null,
        CatalogVariantDescriptor? variant = null, StructureFieldContract? declaredContract = null)
    {
        var reference = new FieldReference(id, new FieldId(localId));
        Fields.Add(new(reference, parent, kind, valueType, member, mapKey, repetition, variant, declaredContract));
        return reference;
    }
}
