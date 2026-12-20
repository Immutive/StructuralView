using System.Collections.Immutable;
namespace Immutive.StructuralView.Engine;

internal sealed partial class FieldCatalog<TSource>
{
    private readonly DefinitionSource structure;

    /// <summary>入力を取得せず、現在の構造をアプリ側の型 ID で保存できる形にします。</summary>
    /// <remarks>格納型とキー型を記録します。取得関数、比較規則、表示規則は保存しません。</remarks>
    public CatalogStructure ExportStructure(Func<Type, string> typeId,
        params CatalogStructure.Contract[] contracts)
        => ExportStructure(typeId, contracts, null);

    internal CatalogStructure ExportWithDeclarations(Func<Type, string> typeId, CatalogDeclarationContracts declarations)
        => ExportStructure(typeId, [], declarations);

    private CatalogStructure ExportStructure(Func<Type, string> typeId, CatalogStructure.Contract[] contracts,
        CatalogDeclarationContracts? declarations)
    {
        ArgumentNullException.ThrowIfNull(typeId);
        ArgumentNullException.ThrowIfNull(contracts);
        var ids = new Dictionary<Type, string>();
        var unique = new HashSet<string>(StringComparer.Ordinal);
        string Identify(Type type)
        {
            if (ids.TryGetValue(type, out var id)) return id;
            id = typeId(type);
            ArgumentException.ThrowIfNullOrWhiteSpace(id, nameof(typeId));
            if (!unique.Add(id)) throw new ArgumentException("Duplicate type ID.", nameof(typeId));
            ids.Add(type, id);
            return id;
        }
        var sources = structure.Export(Identify, declarations);
        return new(sources.Any(s => s.AppliesTo is not null) ? 2 : 1, Id, sources,
            [.. declarations?.Structural() ?? contracts]);
    }
}

// A persistent composition tree retains only schema metadata, never the input mapper.
internal sealed partial class DefinitionSource
{
    private readonly CatalogId? id;
    private readonly SharedCatalogGraph? graph;
    private readonly DefinitionSource? original;
    private readonly DefinitionSource? extension;
    private readonly FieldReference? parent;

    internal DefinitionSource(CatalogId id, SharedCatalogGraph graph) =>
        (this.id, this.graph) = (id, graph);

    private DefinitionSource(DefinitionSource original, DefinitionSource extension, FieldReference? parent) =>
        (this.original, this.extension, this.parent) = (original, extension, parent);

    private readonly CatalogAddition[]? additions;
    private DefinitionSource(DefinitionSource source, CatalogAddition[] additions)
        : this(source.id!, source.graph!) => this.additions = additions;

    internal bool SingleObject => original is null && additions is null && graph?.HasObjectRoot == true;

    internal DefinitionSource Annotate(CatalogAddition[] added) => new(this, added);

    internal void RequireApplied(CatalogAddition[] batch, Func<FieldReference?, IEnumerable<FieldDefinition>> children)
    {
        var expected = batch.Select(a => a.Member).ToHashSet<PathSegment.Member>(ReferenceEqualityComparer.Instance);
        var host = this;
        // Rebinding replays earlier mounts without repeating the public builder's
        // collision checks. Inspect only those parents, including on recursive graphs.
        HashSet<FieldReference?>? seen = null;
        while (host.original is { } original)
        {
            seen ??= [];
            if (seen.Add(host.parent)) CheckNames(children(host.parent), expected);
            host = original;
        }
        if (!host.graph!.ContainsAll(expected))
            throw new ArgumentException("No matching definition in the original catalog.");
    }

    private static void CheckNames(IEnumerable<FieldDefinition> fields, HashSet<PathSegment.Member> batch)
    {
        var names = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (field.Member is not { } member) continue;
            var added = batch.Contains(member);
            if (names.TryGetValue(member.Id, out var wasAdded) && (added || wasAdded))
                throw new ArgumentException("Duplicate member at this placement: " + member.Id);
            names[member.Id] = added;
        }
    }

    internal DefinitionSource Attach(DefinitionSource extra, FieldReference? under) => new(this, extra, under);

    internal ImmutableArray<CatalogStructure.Source> Export(Func<Type, string> typeId,
        CatalogDeclarationContracts? declarations = null)
    {
        var parts = new List<CatalogStructure.Source>();
        var stack = new Stack<(DefinitionSource, FieldReference?)>();
        stack.Push((this, null));
        while (stack.TryPop(out var part))
        {
            var (item, under) = part;
            if (item.original is not null)
            {
                stack.Push((item.extension!, item.parent ?? under));
                stack.Push((item.original, under));
            }
            else
            {
                var schema = item.graph!;
                if (item.additions is null) parts.Add(schema.Export(under, typeId, declarations: declarations));
                else item.ExportAdditions(schema, under, typeId, parts, declarations);
            }
        }
        return [.. parts.OrderBy(p => p.Id.Value, StringComparer.Ordinal)];
    }

    // Remove synthetic edges from the host graph and store each batch once.
    // Parent numbers refer to this export only, including for recursive graphs.
    private void ExportAdditions(SharedCatalogGraph schema, FieldReference? under,
        Func<Type, string> typeId, List<CatalogStructure.Source> parts, CatalogDeclarationContracts? declarations)
    {
        var parents = new Dictionary<PathSegment.Member, List<int>>(ReferenceEqualityComparer.Instance);
        var batches = additions!.GroupBy(a => a.Owner).ToArray();
        foreach (var batch in batches)
        {
            var targets = new List<int>();
            foreach (var field in batch) parents.Add(field.Member, targets);
        }
        bool Extract(int index, PathSegment.Member member)
        {
            if (!parents.TryGetValue(member, out var targets)) return false;
            if (targets.Count == 0 || targets[^1] != index) targets.Add(index);
            return true;
        }
        parts.Add(schema.Export(under, typeId, Extract, declarations));
        foreach (var batch in batches)
        {
            var edges = batch.Select((a, i) => new CatalogStructure.Edge(a.Segment, a.Name, i + 1));
            var root = new CatalogStructure.Node(GroupKind.Object, null, null, [.. edges]);
            var leaves = batch.Select(a => new CatalogStructure.Node(null, typeId(a.ValueType), null, []));
            parts.Add(new(batch.Key, null, [root, .. leaves], id, [.. parents[batch.First().Member]]));
        }
    }

}

internal sealed partial class SharedCatalogGraph
{
    internal bool ContainsAll(HashSet<PathSegment.Member> pending)
    {
        foreach (var member in Members())
            if (pending.Remove(member) && pending.Count == 0) return true;
        return false;
    }

    internal IEnumerable<PathSegment.Member> Members()
    {
        foreach (var node in Nodes())
            foreach (var edge in node.Children)
                if (edge.Member is { } member) yield return member.Identity;
    }

    internal IEnumerable<CatalogShape> ObjectShapes()
    {
        foreach (var node in Nodes())
            if (node.Shape.Kind == CatalogKind.Object) yield return node.Shape;
    }

    private IEnumerable<Node> Nodes()
    {
        var seen = new HashSet<Node> { root };
        var queue = new Queue<Node>();
        queue.Enqueue(root);
        while (queue.TryDequeue(out var node))
        {
            yield return node;
            foreach (var edge in node.Children)
                if (seen.Add(edge.Child)) queue.Enqueue(edge.Child);
        }
    }

    internal CatalogStructure.Source Export(FieldReference? parent, Func<Type, string> typeId,
        Func<int, PathSegment.Member, bool>? extract = null, CatalogDeclarationContracts? declarations = null)
    {
        if (declarations is not null && root.Shape.ScalarContract is { } rootContract)
            declarations.Fields.TryAdd(new(id, new("auto:")), rootContract);
        var prefixes = OverridePrefixes(declarations);
        var trackPaths = declarations is not null && (HasDeclaredContracts || prefixes is not null);
        var queue = new List<(Node Node, string? Path)> { (root, trackPaths ? "auto:" : null) };
        var indices = new Dictionary<Node, int> { [root] = 0 };
        var result = ImmutableArray.CreateBuilder<CatalogStructure.Node>();
        for (int i = 0; i < queue.Count; i++)
        {
            var (node, path) = queue[i];
            var edges = ImmutableArray.CreateBuilder<CatalogStructure.Edge>(node.Children.Length);
            foreach (var edge in node.Children)
            {
                if (edge.Member is { } field && extract?.Invoke(i, field.Identity) == true) continue;
                var next = path is null ? null : Append(path, edge.Segment);
                if (declarations is not null && edge.DeclaredContract is { } declared)
                    declarations.Fields.TryAdd(new(id, new(edge.Member?.FieldId ?? next!)), declared);

                // Only the finite paths to overrides are unique. A recursive
                // edge below the override returns to the shared declaration.
                int target = queue.Count;
                if ((next is not null && prefixes?.Contains(next) == true) || indices.TryAdd(edge.Child, target))
                    queue.Add((edge.Child, next));
                else target = indices[edge.Child];
                edges.Add(new(edge.Segment, edge.Member?.FieldId, target));
            }
            var shape = node.Shape;
            GroupKind? kind = shape.Kind switch
            {
                CatalogKind.Object => GroupKind.Object,
                CatalogKind.Sequence => GroupKind.Sequence,
                CatalogKind.Map => GroupKind.Map,
                CatalogKind.KeyedSequence => GroupKind.KeyedSequence,
                CatalogKind.Set => GroupKind.Set,
                CatalogKind.Scalar => null,
                _ => throw new NotSupportedException("Unknown catalog kind.")
            };
            result.Add(new(kind, kind is null ? typeId(shape.Type) : null,
                shape.KeyType is { } key ? typeId(key) : null, edges.DrainToImmutable(),
                kind == GroupKind.Map && shape.Type.IsArray ? shape.Type.GetArrayRank() : null, shape.KeyPolicyId));
        }
        return new(id, parent, result.ToImmutable());
    }
}
