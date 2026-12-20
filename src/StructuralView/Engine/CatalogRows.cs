namespace Immutive.StructuralView.Engine;

internal sealed partial class FieldCatalog<TSource>
{
    // Attached projections describe extra views, not members of the source object.
    internal SharedCatalogGraph.Node SourceRoot => structure.SourceRoot;
    private Func<object, object?>? mapToSource;
    internal object? ReadSource(object input) => mapToSource is null ? input : mapToSource(input);
}

internal sealed partial class DefinitionSource
{
    internal SharedCatalogGraph.Node SourceRoot
    {
        get
        {
            var source = this;
            while (source.original is not null) source = source.original;
            return source.graph!.Root;
        }
    }
}

// Traverse the bound collection without projecting a read tree. Preserve the key type,
// comparer and policy ID used by Inspect, including a schema-specific key override.
internal static class CatalogRows
{
    internal static IEnumerable<(PathSegment, object?)> Sequence<T>(IEnumerable<T> rows)
    {
        _ = BclCollectionPolicies.Instance.SequenceKind(rows);
        int index = 0;
        foreach (var row in rows) yield return (new PathSegment.Index(index++), row);
    }

    internal static IEnumerable<(PathSegment, object?)> Keyed<T, K>(IEnumerable<T> rows,
        Func<T, K> key, IEqualityComparer<K> comparer, string? policyId) where K : notnull
    {
        BclCollectionPolicies.Instance.RequireDefaultSequencePolicy(rows);
        var metadata = ScalarMetadata.Create(comparer, policyId);
        var (items, index) = InspectionRuntime.CaptureKeyedElements(rows, key, comparer);
        for (int i = 0; i < items.Count; i++)
            yield return (new PathSegment.Key(index.Keys[i], metadata), items[i]);
    }

    internal static IEnumerable<(PathSegment, object?)> Map<K, V>(IReadOnlyDictionary<K, V> map) where K : notnull
    {
        var (comparer, _, _) = BclCollectionPolicies.Instance.MapPolicy(map);
        var metadata = ScalarMetadata.Create(comparer, null);
        foreach (var pair in map) yield return (new PathSegment.Key(pair.Key, metadata), pair.Value);
    }

    internal static IEnumerable<(PathSegment, object?)> Set<T>(IReadOnlySet<T> set)
    {
        var metadata = ScalarMetadata.Create(BclCollectionPolicies.Instance.SetPolicy(set), null);
        foreach (var value in set) yield return (new PathSegment.Key(value, metadata), value);
    }
}
