using System.Collections.Immutable;

namespace Immutive.StructuralView.Engine;

// 表示名の検査情報は投影規則や論理 ID に混ぜない。翻訳だけを持つ項目は元の配置を再利用できる。
internal sealed record DisplayDefaults(ProjectionOverride? Projection, ImmutableArray<StructureResourceKey> Resources,
    StructureResourceKey? Separator)
{
    internal static DisplayDefaults? Create(StructureDisplayAttribute? display,
        ImmutableArray<StructureResourceKey> resources, Type? defaultResource)
    {
        if (display is null) return resources.IsEmpty ? null : new(null, resources, null);
        if (!Enum.IsDefined(display.CollectionDisplay))
            throw new ArgumentOutOfRangeException(nameof(display.CollectionDisplay));
        if (display.Flatten && display.CollectionDisplay != StructureCollectionDisplay.Original)
            throw new ArgumentException("Only an object group can be flattened.");
        if (!display.Flatten && (display.FlattenSeparator is not null || display.FlattenSeparatorKey is not null))
            throw new ArgumentException("A separator requires a flattened group.");
        if (display.FlattenSeparatorResourceType is not null && display.FlattenSeparatorKey is null)
            throw new ArgumentException("A separator resource type requires a key.");

        StructureResourceKey? separator = display.FlattenSeparatorKey is { } key
            ? new(display.FlattenSeparatorResourceType ?? defaultResource ??
                throw new ArgumentException("A separator key requires a resource type."), key)
            : null;
        var projection = display.Hidden || display.Flatten || display.CollectionDisplay != StructureCollectionDisplay.Original
            ? new ProjectionOverride(Ignore: display.Hidden, Flatten: display.Flatten,
                ComposeName: display.FlattenSeparator is not null || separator is not null,
                Separator: display.FlattenSeparator ?? ".", Shape: (ProjectionShape)display.CollectionDisplay,
                SeparatorProvider: separator is null ? null : separator.GetString)
            : null;
        return new(projection, resources, separator);
    }

    // 型やメンバーの分解・照合規則を反映した後、実際に表示する構造を検証する。
    internal void ValidateShape(string member, CatalogShape shape)
    {
        if (Projection is not { } projection) return;
        if (projection.Flatten == true && (shape.Kind != CatalogKind.Object || shape.Type.IsArray) ||
            projection.Shape == ProjectionShape.AsEntries && shape.Kind != CatalogKind.Map ||
            projection.Shape == ProjectionShape.AsList && shape.Kind != CatalogKind.KeyedSequence)
            throw new InvalidOperationException($"Invalid display shape for {member}.");
    }

    internal static ProjectionOverride? WithOrder(DisplayDefaults? defaults, int? order)
        => order is null ? defaults?.Projection : (defaults?.Projection ?? new()) with { Order = order };
}

internal sealed partial class FieldCatalog<TSource>
{
    internal IEnumerable<CatalogShape> ObjectShapes() => structure.Graphs().SelectMany(graph => graph.ObjectShapes());

    internal IEnumerable<DisplayDefaults> DisplayDefaults()
    {
        foreach (var graph in structure.Graphs())
        {
            if (graph.RootDisplay is { } root) yield return root;
            foreach (var member in graph.Members())
                if (member.DisplayDefaults is { } defaults)
                    yield return defaults;
        }
    }
}

internal sealed partial class SharedCatalogGraph
{
    // Reflection ではルート自体が列挙値や一覧の場合にも表示名がある。
    internal DisplayDefaults? RootDisplay { get; set; }
}

internal sealed partial class DefinitionSource
{
    // 保存と同じ合成単位で調べる。再帰や複数箇所への配置を深さ制限なしで検査できる。
    internal IEnumerable<SharedCatalogGraph> Graphs()
    {
        var stack = new Stack<DefinitionSource>();
        stack.Push(this);
        while (stack.TryPop(out var item))
        {
            if (item.original is not null)
            {
                stack.Push(item.extension!);
                stack.Push(item.original);
                continue;
            }
            yield return item.graph!;
        }
    }
}
