namespace Immutive.StructuralView.Engine;

internal sealed partial class CatalogStructure
{
    private static ArgumentException Invalid() => new("Invalid catalog structure.");

    private static void Text(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw Invalid();
        FieldSelectionSnapshot.RequireText(value);
    }

    private void Validate()
    {
        if (Sources.IsDefaultOrEmpty) throw Invalid();
        var byId = new Dictionary<CatalogId, Source>();
        var pinned = new Dictionary<FieldReference, Node>();
        foreach (var source in Sources)
        {
            if (source?.Id is null || source.Nodes.IsDefaultOrEmpty || !byId.TryAdd(source.Id, source))
                throw Invalid();
            Text(source.Id.Value);
            ValidateSource(source, pinned);
        }
        if (!byId.TryGetValue(Root, out var root) || root.Parent is not null || root.AppliesTo is not null)
            throw Invalid();
        if ((Version == 2) != Sources.Any(source => source.AppliesTo is not null)) throw Invalid();
        if (Contracts.IsDefault) throw Invalid();
        var seenContracts = new HashSet<FieldReference>();
        foreach (var contract in Contracts)
        {
            if (contract?.Reference is not { } reference || !seenContracts.Add(reference) ||
                !byId.TryGetValue(reference.CatalogId, out var owner) ||
                (pinned.GetValueOrDefault(reference) ?? Automatic(owner, reference.FieldId.Value)) is not { Kind: null } ||
                (contract.UnitId is null && contract.CalculationId is null)) throw Invalid();
            if (contract.UnitId is not null) Text(contract.UnitId);
            if (contract.CalculationId is not null) Text(contract.CalculationId);
        }
        foreach (var source in Sources)
        {
            if (source.AppliesTo is { } targetId)
            {
                if (!byId.TryGetValue(targetId, out var destination)) throw Invalid();
                ValidatePlacement(source, destination);
                continue;
            }
            if (source.Parents is not null) throw Invalid();
            if (source.Parent is not { } parent) continue;
            if (!byId.TryGetValue(parent.CatalogId, out var host) || host.AppliesTo is not null) throw Invalid();
            var target = pinned.GetValueOrDefault(parent) ?? Automatic(host, parent.FieldId.Value);
            if (target?.Kind != GroupKind.Object) throw Invalid();
            var seen = new HashSet<CatalogId>();
            for (var current = source; current.Parent is { } owner; )
            {
                if (!seen.Add(current.Id) || !byId.TryGetValue(owner.CatalogId, out current)) throw Invalid();
            }
        }
    }

    private static void ValidatePlacement(Source source, Source host)
    {
        if (source.Parent is not null || host.AppliesTo is not null ||
            source.Parents is not { IsDefaultOrEmpty: false } parents) throw Invalid();
        var seen = new HashSet<int>();
        foreach (var index in parents)
            if ((uint)index >= (uint)host.Nodes.Length || host.Nodes[index].Kind != GroupKind.Object ||
                !seen.Add(index)) throw Invalid();

        var root = source.Nodes[0];
        if (root.Kind != GroupKind.Object || root.Children.IsEmpty) throw Invalid();
        foreach (var edge in root.Children)
            if (edge.FixedId is not { } name || name.StartsWith("auto:s:", StringComparison.Ordinal) ||
                edge.Segment != "m:" + FieldPathEncoding.Encode(name) || source.Nodes[edge.Target].Kind is not null)
                throw Invalid();
    }

    private static void ValidateSource(Source source, Dictionary<FieldReference, Node> pinned)
    {
        var nodes = source.Nodes;
        var seen = new HashSet<int> { 0 };
        var queue = new Queue<int>();
        queue.Enqueue(0);
        var shared = new HashSet<int>();
        var fixedIds = new List<FieldReference>();
        while (queue.TryDequeue(out int index))
        {
            var node = nodes[index];
            if (node is null || node.Children.IsDefault) throw Invalid();
            if (node.ArrayRank is { } rank && (node.Kind != GroupKind.Map || rank is < 2 or > 32)) throw Invalid();
            bool scalar = node.Kind is null;
            bool keyed = node.Kind is GroupKind.Map or GroupKind.Set or GroupKind.KeyedSequence;
            if ((node.ValueTypeId is not null) != scalar || (node.KeyTypeId is not null) != keyed)
                throw Invalid();
            if (scalar) Text(node.ValueTypeId);
            if (keyed) Text(node.KeyTypeId);
            if (node.KeyPolicyId is not null)
            {
                if (node.Kind != GroupKind.KeyedSequence) throw Invalid();
                Text(node.KeyPolicyId);
            }
            var segments = new HashSet<string>(StringComparer.Ordinal);
            foreach (var edge in node.Children)
            {
                if (edge?.Segment is null || !segments.Add(edge.Segment) ||
                    (uint)edge.Target >= (uint)nodes.Length) throw Invalid();
                if (node.Kind == GroupKind.Object)
                {
                    if (!edge.Segment.StartsWith("m:", StringComparison.Ordinal) ||
                        FieldPathEncoding.Encode(Uri.UnescapeDataString(edge.Segment[2..])) != edge.Segment[2..])
                        throw Invalid();
                }
                if (edge.FixedId is { } name)
                {
                    Text(name);
                    var reference = new FieldReference(source.Id, new(name));
                    if (node.Kind != GroupKind.Object || !pinned.TryAdd(reference, nodes[edge.Target])) throw Invalid();
                    fixedIds.Add(reference);
                }
                if (seen.Add(edge.Target)) queue.Enqueue(edge.Target);
                else shared.Add(edge.Target);
            }
            bool valid = node.Kind switch
            {
                null => segments.Count == 0,
                GroupKind.Object => true,
                GroupKind.Sequence or GroupKind.Set or GroupKind.KeyedSequence => segments.SetEquals(["e"]),
                GroupKind.Map => segments.SetEquals(["k", "e"]) &&
                    nodes[node.Children.Single(e => e.Segment == "k").Target]?.ValueTypeId == node.KeyTypeId,
                _ => false
            };
            if (!valid) throw Invalid();
        }
        if (seen.Count != nodes.Length) throw Invalid();
        // A fixed ID must identify a single occurrence, including in a cyclic graph.
        foreach (var index in shared) queue.Enqueue(index);
        while (queue.TryDequeue(out int index))
        foreach (var edge in nodes[index].Children)
        {
            if (edge.FixedId is not null) throw Invalid();
            if (shared.Add(edge.Target)) queue.Enqueue(edge.Target);
        }
        foreach (var reference in fixedIds)
            if (Automatic(source, reference.FieldId.Value) is not null) throw Invalid();
    }

    private static Node? Automatic(Source source, string name) => Automatic(source, name, out _);

    private static Node? Automatic(Source source, string name, out FieldReference? parent)
    {
        parent = source.Parent;
        if (!name.StartsWith("auto:", StringComparison.Ordinal)) return null;
        var node = source.Nodes[0];
        if (name.Length == 5) return node.Kind == GroupKind.Object ? null : node;
        Edge? last = null;
        int end = name.LastIndexOf('/');
        string? parentId = node.Kind == GroupKind.Object ? null : "auto:";
        foreach (var segment in name[5..].Split('/'))
        {
            parentId = last?.FixedId ?? (last is null ? parentId : null);
            last = node.Children.FirstOrDefault(e => e.Segment == segment);
            if (last is null) return null;
            node = source.Nodes[last.Target];
        }
        if (end >= 5) parentId ??= name[..end];
        if (parentId is not null) parent = new(source.Id, new(parentId));
        return last?.FixedId is null ? node : null;
    }
}
