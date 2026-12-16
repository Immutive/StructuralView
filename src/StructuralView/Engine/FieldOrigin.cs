using System.Diagnostics.CodeAnalysis;

namespace Immutive.StructuralView.Engine;

internal sealed partial class FieldCatalog<TSource>
{
    private CatalogPlan<TSource>.PathIndex<FieldDefinition>? origins;
    private Action<CatalogPlan<TSource>.PathIndex<FieldDefinition>>? mountedParents;

    /// <summary>このカタログの選択から投影した行を、表示上の位置やラベルに依存せずに解決します。</summary>
    /// <remarks>同じインスタンスの選択を使ってください。ルート、合成用の親、辞書の見出し、
    /// モデルの直接投影、別カタログの行は false です。入力の値は読み直しません。</remarks>
    public bool TryGetField(ProjectedNode row, [NotNullWhen(true)] out FieldDefinition? field)
    {
        ArgumentNullException.ThrowIfNull(row);
        field = row.Role switch
        {
            ProjectionRole.Node => ResolveOrigin(row.Origin.Path, IsMapKey(row.Origin.Node)),
            ProjectionRole.MapKey => ResolveOrigin(row.Origin.Path, mapKey: true),
            _ => null
        };
        return field is not null;
    }

    /// <summary>このカタログの選択による変更から、対応する論理項目を取得します。</summary>
    /// <remarks>並べ替えは繰り返し自体を返します。計算式の依存元は推論しません。
    /// 直接比較や別カタログの結果、対応する定義がない変更は false です。</remarks>
    public bool TryGetField(Change change, [NotNullWhen(true)] out FieldDefinition? field)
    {
        ArgumentNullException.ThrowIfNull(change);
        field = change switch
        {
            Change.Added added => ResolveOrigin(added.Path, IsMapKey(added.After)),
            Change.Removed removed => ResolveOrigin(removed.Path, IsMapKey(removed.Before)),
            // Comparing two different selections can put a key and a value at
            // the same path. Only the individual rows have unambiguous origins.
            Change.Modified modified when IsMapKey(modified.Before) == IsMapKey(modified.After)
                => ResolveOrigin(modified.Path, IsMapKey(modified.After)),
            Change.Reordered reordered => ResolveOrigin(reordered.Path, mapKey: false),
            _ => null
        };
        return field is not null;
    }

    private static bool IsMapKey(StructureNode node) => node is StructureNode.Scalar { IsMapKey: true };

    private FieldDefinition? ResolveOrigin(StructurePath path, bool mapKey)
    {
        if (path.IsRoot) return null;
        var root = path;
        while (root.Parent is { } parent) root = parent;
        if (declaration is not null)
            return declaration.Origins.TryGetValue(root, out var subset) ? subset.ResolveOrigin(path, mapKey) : null;
        if (!ReferenceEquals(root, Plan.SelectionRoot.Path)) return null;

        var index = Volatile.Read(ref origins) ?? LazyInitializer.EnsureInitialized(ref origins, BuildOrigins);
        return index.Find(path, mapKey);
    }

    private CatalogPlan<TSource>.PathIndex<FieldDefinition> BuildOrigins()
    {
        // Match qualified IDs once. A synthetic namespace has no public definition.
        var definitions = Fields.ToDictionary(f => Resolve(f.Reference), StringComparer.Ordinal);
        var index = new CatalogPlan<TSource>.PathIndex<FieldDefinition>();
        foreach (var field in Plan.Fields)
            if (definitions.TryGetValue(field.Id, out var definition)) index.Add(field.Steps, definition);
        foreach (var group in Plan.Groups)
            if (definitions.TryGetValue(group.Id, out var definition)) index.Add(group.Steps, definition);
        mountedParents?.Invoke(index);
        return index;
    }
}
