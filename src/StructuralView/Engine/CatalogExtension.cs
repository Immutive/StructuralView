using System.Collections.Immutable;

namespace Immutive.StructuralView.Engine;

// Rebind only the original provider. Each immutable transform consumes the
// previous result, including across MapSource changes of the input type.
// The queue holds no input data and never replays user definition callbacks.
internal sealed record CatalogRecipe(Func<CatalogAddition[], object> Bind, CatalogAddition[] Additions,
    ImmutableQueue<Func<object, object>> Steps);

internal sealed partial class FieldCatalog<TSource>
{
    private CatalogRecipe? recipe;

    /// <summary>元のカタログで宣言型が T と一致する全オブジェクトに単一値を追加します。</summary>
    /// <remarks>再帰する子孫を含みます。別途合成したカタログは各々で拡張してください。
    /// 追加元には一意な ID を付け、define 内では Scalar を使います。</remarks>
    /// <exception cref="ArgumentException">追加先がないか、追加元の ID または項目名が重複しています。</exception>
    public FieldCatalog<TSource> Extend<T>(CatalogId id, Action<FieldSchema<T>.ScalarBuilder> define)
        => AddScalars(null, id, define);

    /// <summary>元のカタログで指定した定義を共有するすべての箇所に単一値を追加します。</summary>
    /// <remarks>同じ型でも別の定義には適用しません。追加元には一意な ID を付け、define 内では Scalar を使います。</remarks>
    /// <exception cref="ArgumentException">追加先がないか、追加元の ID または項目名が重複しています。</exception>
    public FieldCatalog<TSource> Extend<T>(FieldSchema<T> schema, CatalogId id, Action<FieldSchema<T>.ScalarBuilder> define)
        => AddScalars(schema ?? throw new ArgumentNullException(nameof(schema)), id, define);

    internal FieldCatalog<TSource> AddScalars<T>(FieldSchema<T>? scope, CatalogId id, Action<CatalogAddition.Batch<T>> define)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(define);
        var current = recipe ?? throw new InvalidOperationException("Expected a complete catalog.");
        if (id == Id || current.Additions.Any(a => a.Owner == id))
            throw new ArgumentException("Duplicate catalog namespace.", nameof(id));
        var batch = new CatalogAddition.Batch<T>(id, scope).Build(define);
        CatalogAddition[] additions = [.. current.Additions, .. batch];
        var result = current.Bind(additions);
        foreach (var step in current.Steps) result = step(result);
        var catalog = (FieldCatalog<TSource>)result;
        catalog.structure.RequireApplied(batch, catalog.Children);
        catalog.recipe = current with { Additions = additions };
        return catalog;
    }

    internal static FieldCatalog<TSource> BindRoot(Func<CatalogAddition[]?, FieldCatalog<TSource>> create)
    {
        var result = create(null);
        result.recipe = new(additions => create(additions).WithAdditions(additions), [], ImmutableQueue<Func<object, object>>.Empty);
        return result;
    }

    // Attach the recipe only to fresh, complete catalogs, never to a reduced plan.
    private FieldCatalog<TInput> Then<TInput>(FieldCatalog<TInput> result,
        Func<FieldCatalog<TSource>, FieldCatalog<TInput>> operation)
    {
        result.mapToSource = mapToSource;
        if (recipe is { } current)
            result.recipe = current with { Steps = current.Steps.Enqueue(o => operation((FieldCatalog<TSource>)o)) };
        return result;
    }

    private FieldCatalog<TSource> WithAdditions(CatalogAddition[] additions)
    {
        var annotated = structure.Annotate(additions);
        // A single scalar needs no dictionaries to map between its declaration
        // and a placement. For a batch, index each declaration exactly once.
        var single = additions.Length == 1 ? additions[0] : null;
        Dictionary<CatalogId, Dictionary<string, CatalogAddition>>? owners = null;
        Dictionary<PathSegment.Member, CatalogAddition>? members = null;
        if (single is null)
        {
            owners = [];
            members = new(ReferenceEqualityComparer.Instance);
            foreach (var addition in additions)
            {
                if (!owners.TryGetValue(addition.Owner, out var group))
                    owners.Add(addition.Owner, group = new(StringComparer.Ordinal));
                group.Add(addition.Segment, addition);
                members.Add(addition.Member, addition);
            }
        }
        FieldDefinition Describe(FieldDefinition f)
        {
            if (f.Member is not { } member) return f;
            if (single is not null) return ReferenceEquals(single.Member, member) ? f.QualifyAddition(single) : f;
            return members!.TryGetValue(member, out var rule) ? f.QualifyAddition(rule) : f;
        }
        FieldReference Physical(FieldReference reference)
        {
            var path = reference.FieldId.Value;
            if (!path.StartsWith("auto:", StringComparison.Ordinal)) return reference;
            int offset = Math.Max(5, path.LastIndexOf('/') + 1);
            if (single is not null)
                return single.Owner == reference.CatalogId && path.AsSpan(offset).SequenceEqual(single.Segment)
                    ? single.Physical(Id, reference, offset) : reference;
            return owners!.TryGetValue(reference.CatalogId, out var group) &&
                group.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(path.AsSpan(offset), out var rule)
                ? rule.Physical(Id, reference, offset) : reference;
        }
        if (declaration is null)
        {
            var fields = Array.AsReadOnly(Fields.Select(Describe).ToArray());
            // Use the same ID qualification as ordinary catalog composition.
            // Mappers and comparison policies then carry the namespace with the plan.
            IEnumerable<CatalogId> idsToQualify = single is null ? owners!.Keys.Append(Id) : [single.Owner, Id];
            var prefixes = idsToQualify.ToDictionary(id => id, CatalogPlan<TSource>.NamespacePrefix);
            var ids = Enumerable.Range(0, Fields.Count).ToDictionary(i => Fields[i].Reference.FieldId.Value,
                i => CatalogPlan<TSource>.Qualify(fields[i].Reference), StringComparer.Ordinal);
            return new(Id, fields, prefixes, Plan.BindIds(ids), annotated);
        }

        FieldDefinition? Find(FieldReference reference)
        {
            var field = declaration.Index.Find(Physical(reference)) is { } f ? Describe(f) : null;
            return field?.Reference == reference ? field : null;
        }
        var catalogIndex = new CatalogIndex(declaration.Index.ReachesCycle, Find,
            parent => declaration.Index.Children(parent).Select(Describe));
        return new(Id, new Declaration(catalogIndex, paths =>
            Reduce(paths.Select(Physical).ToHashSet()).WithAdditions(additions), InspectStructure), annotated);
    }
}
