using static Immutive.StructuralView.Engine.FieldPathEncoding;

namespace Immutive.StructuralView.Engine;

// One node per bound shape resolver, not per CLR type or absolute path. Only
// edges carry member identity; each occurrence gets its own path and parent.
internal sealed partial class SharedCatalogGraph
{
    internal sealed record Edge(string Segment, CatalogMember? Member, Node Child)
    {
        internal StructureFieldContract? DeclaredContract => Member?.Identity.DeclaredContract ?? Child.Shape.ScalarContract;
    }
    internal sealed class Node(CatalogShape shape)
    {
        internal CatalogShape Shape => shape;
        internal Edge[] Children { get; private set; } = [];
        // Before linking, an incoming edge points back to an active ancestor.
        internal bool ReachesCycle { get; private set; } = true;
        internal bool HasPinnedId { get; private set; }
        private Dictionary<string, Edge>? byName;

        internal void Link(Edge[] children)
        {
            Children = children;
            HasPinnedId = children.Any(e => e.Member?.FieldId != null || e.Child.HasPinnedId);
            if (children.Length > 8)
                byName = children.ToDictionary(e => e.Segment, StringComparer.Ordinal);
            ReachesCycle = children.Any(e => e.Child.ReachesCycle);
        }

        internal Edge? Find(ReadOnlySpan<char> part)
        {
            if (byName is not null)
                return byName.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(part, out var match) ? match : null;
            foreach (var child in Children)
                if (part.SequenceEqual(child.Segment)) return child;
            return null;
        }
    }

    private readonly Node root;
    internal Node Root => root;
    private readonly CatalogId id;
    private readonly Dictionary<string, string> pinned = new(StringComparer.Ordinal);
    internal bool HasObjectRoot => root.Shape.Kind == CatalogKind.Object;
    internal bool IsRecursive => root.ReachesCycle;
    internal bool HasDeclaredContracts { get; private set; }

    internal bool ReachesCycle(FieldReference? parent) => parent is null
        ? IsRecursive
        : ResolveField(parent, out _)?.Child.ReachesCycle == true;

    internal SharedCatalogGraph(CatalogId id, CatalogShape shape, IReadOnlyDictionary<string, string>? fixedIds = null)
    {
        this.id = id;
        var nodes = new Dictionary<Func<CatalogShape>, Node>();
        var reused = new HashSet<Node>();
        root = new(shape);
        Build(root, "auto:");
        // Check after linking: an absolute ID behind a back edge would
        // otherwise refer to infinitely many occurrences of the same member.
        if (reused.Any(node => node.HasPinnedId) || fixedIds is not null && fixedIds.Count != pinned.Count)
            throw new ArgumentException("Duplicate field or group identity in a reused definition.");
        if (fixedIds is not null) RequireUniqueDeclarations();
        foreach (var (name, path) in pinned)
            if (name != path && Locate(name) is { } edge && edge.Member?.FieldId is null) throw Duplicate(name);

        // Separate binding addresses may produce several nodes for one declaration.
        // A path override must not silently detach one of those occurrences.
        void RequireUniqueDeclarations()
        {
            var manual = new HashSet<PathSegment.Member>(ReferenceEqualityComparer.Instance);
            var declared = new HashSet<(Type, string)>();
            foreach (var path in fixedIds!.Keys)
            {
                var member = Locate(path)!.Member!.Identity;
                if (member.DeclaringType is { } type) declared.Add((type, member.Id));
                else manual.Add(member);
            }
            foreach (var node in nodes.Values.Prepend(root))
                foreach (var edge in node.Children)
                    if (edge.Member is { FieldId: null, Identity: var member } &&
                        (member.DeclaringType is { } type ? declared.Contains((type, member.Id)) : manual.Contains(member)))
                        throw new ArgumentException("A fixed ID requires a unique member declaration.");
        }

        Node Resolve(Func<CatalogShape> describe, string path)
        {
            if (nodes.TryGetValue(describe, out var existing))
            {
                reused.Add(existing);
                return existing;
            }
            var node = new Node(describe());
            nodes.Add(describe, node);
            Build(node, path);
            return node;
        }

        void Build(Node node, string path)
        {
            var current = node.Shape;
            if (current.Kind == CatalogKind.Scalar)
            {
                if (current.ScalarContract is not null) HasDeclaredContracts = true;
                node.Link([]);
                return;
            }
            var children = new List<Edge>();
            if (current.Kind == CatalogKind.Object)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var original in current.Members!.OrderBy(m => m.Identity.Id, StringComparer.Ordinal))
                {
                    var segment = "m:" + Encode(original.Identity.Id);
                    var next = Append(path, segment);
                    if (!names.Add(segment)) throw Duplicate(next);
                    var member = fixedIds?.TryGetValue(next, out var assigned) == true
                        ? original with { FieldId = assigned } : original;
                    if (member.FieldId is { } name)
                    {
                        ArgumentException.ThrowIfNullOrWhiteSpace(name);
                        _ = Utf8.GetByteCount(name);
                        if (!pinned.TryAdd(name, next)) throw Duplicate(name);
                    }
                    if (member.Identity.DeclaredContract is not null) HasDeclaredContracts = true;
                    var child = Resolve(member.Shape, next);
                    // 再帰する枝でも確定済みの形状だけを使い、子孫をたどり直さない。
                    member.Identity.DisplayDefaults?.ValidateShape(member.Identity.Id, child.Shape);
                    children.Add(new(segment, member, child));
                }
            }
            else if (current.Kind is CatalogKind.Sequence or CatalogKind.KeyedSequence or CatalogKind.Map or CatalogKind.Set)
            {
                if (current.Kind == CatalogKind.Map)
                {
                    var key = new Node(new(current.KeyType!, CatalogKind.Scalar));
                    key.Link([]);
                    children.Add(new("k", null, key));
                }
                children.Add(new("e", null, Resolve(current.Element!, Append(path, "e"))));
            }
            else throw new NotSupportedException("Unsupported catalog shape: " + path);
            node.Link(children.ToArray());
        }
    }

    private static ArgumentException Duplicate(string id) => new("Duplicate field or group identity: " + id);
    private static string Append(string path, string part) => path == "auto:" ? path + part : path + "/" + part;

    private Edge? Locate(string path)
    {
        if (!path.StartsWith("auto:", StringComparison.Ordinal)) return null;
        var edge = new Edge("", null, root);
        if (path.Length == 5) return edge;
        var segments = path.AsSpan(5);
        foreach (var range in segments.Split('/'))
        {
            edge = edge.Child.Find(segments[range]);
            if (edge is null) return null;
        }
        return edge;
    }

    private Edge? ResolveField(FieldReference reference, out string path)
    {
        path = reference.FieldId.Value;
        if (reference.CatalogId != id) return null;
        if (pinned.TryGetValue(path, out var mapped))
        {
            path = mapped;
            return Locate(path);
        }
        if (path == "auto:" && root.Shape.Kind == CatalogKind.Object) return null;
        var edge = Locate(path);
        return edge?.Member?.FieldId is null ? edge : null;
    }

    internal FieldDefinition? Find(FieldReference reference)
    {
        if (ResolveField(reference, out var path) is not { } edge) return null;
        FieldReference? parent = null;
        int slash = path.LastIndexOf('/');
        if (slash >= 0)
        {
            var prefix = path[..slash];
            var explicitId = pinned.Count == 0 ? null : Locate(prefix)!.Member?.FieldId;
            parent = new(id, new(explicitId ?? prefix));
        }
        else if (path != "auto:" && root.Shape.Kind != CatalogKind.Object) parent = new(id, new("auto:"));
        return Describe(path, edge, parent);
    }

    internal IEnumerable<FieldDefinition> Children(FieldReference? parent)
    {
        if (parent is null && root.Shape.Kind != CatalogKind.Object)
        {
            yield return Describe("auto:", new("", null, root), null);
            yield break;
        }
        string path = "auto:";
        var node = parent is null ? root : ResolveField(parent, out path)?.Child;
        if (node is null) yield break;
        foreach (var edge in node.Children)
            yield return Describe(Append(path, edge.Segment), edge, parent);
    }

    private FieldDefinition Describe(string path, Edge edge, FieldReference? parent)
    {
        var node = edge.Child;
        var shape = node.Shape;
        var reference = new FieldReference(id, new(edge.Member?.FieldId ?? path));
        var member = edge.Member?.Identity;
        bool key = edge.Segment == "k";
        return shape.Kind switch
        {
            CatalogKind.Scalar => new(reference, parent, FieldKind.Scalar, shape.Type, member, key, null,
                key ? null : shape.Variant ?? CatalogVariantDescriptor.Standard(shape.Type), shape.ScalarContract),
            CatalogKind.Object => new(reference, parent, FieldKind.Group, null, member, false, null),
            _ => new(reference, parent, FieldKind.Repeated, null, member, false,
                new(shape.Kind, node.Children[^1].Child.Shape.Type, shape.KeyType, shape.KeyPolicyId))
        };
    }

    // Supply a finite subset to the ordinary metadata visitor. The evaluator
    // still uses the complete, original bound schema and physical element slots.
    internal CatalogShape Select(HashSet<FieldReference> requested)
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in requested)
        {
            // A schema may be navigated arbitrarily far. Only materialize
            // paths that can be evaluated within the existing input limit.
            if (ResolveField(reference, out var path) is not { } resolved) continue;
            int segments = path == "auto:" ? 0 : path.AsSpan().Count('/') + 1;
            if (segments > TraversalState.MaxDepth) continue;
            // A scalar needs only its ancestors. A collection selected as an
            // extension point also needs the collection and an object element.
            if (segments > TraversalState.MaxDepth - 2 && resolved.Child.Shape.Kind != CatalogKind.Scalar)
                continue;
            while (paths.Add(path) && path.LastIndexOf('/') is >= 0 and var slash)
                path = path[..slash];
        }
        return SelectNode(root, "auto:", true);

        CatalogShape SelectNode(Node node, string path, bool mount)
        {
            var shape = node.Shape;
            if (shape.Kind == CatalogKind.Scalar) return shape;
            if (shape.Kind != CatalogKind.Object)
            {
                var element = node.Children[^1].Child;
                var next = Append(path, "e");
                // A map key can be selected without its value. Never follow
                // an unrequested collection edge (the value may itself be a map).
                // Object members are still needed to check extension placement.
                return shape with { Element = () => element.Shape.Kind != CatalogKind.Object && !paths.Contains(next)
                    ? new(element.Shape.Type, CatalogKind.Omitted)
                    : SelectNode(element, next, paths.Contains(path)) };
            }
            var members = new List<CatalogMember>();
            foreach (var edge in node.Children)
            {
                var next = Append(path, edge.Segment);
                // Keep occupied mount points visible when validating an extension.
                if (paths.Contains(next) || mount && edge.Member!.Identity.Id.StartsWith("catalog:", StringComparison.Ordinal))
                    members.Add(edge.Member! with { Shape = () => SelectNode(edge.Child, next, false) });
            }
            return shape with { Members = members };
        }
    }
}
