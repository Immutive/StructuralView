namespace Immutive.StructuralView.Engine;

internal sealed partial class CatalogStructure
{
    private delegate void VisitParent(int? before, int? after, string path,
        FieldReference? oldParent, FieldReference? newParent);

    private static ILookup<CatalogId, Source> IndexPlacements(IEnumerable<Source> sources) =>
        sources.Where(s => s.AppliesTo is not null).ToLookup(s => s.AppliesTo!);

    // Node numbers are local to a source and may change between exports. Compare
    // the rules attached at each matching path, never the numbers themselves.
    private static VisitParent ComparePlacements(CatalogId host, IEnumerable<Source> before,
        IEnumerable<Source> after, Dictionary<FieldReference, Contract> oldContracts,
        Dictionary<FieldReference, Contract> newContracts, List<Difference> result)
    {
        static Dictionary<int, Dictionary<CatalogId, Source>> Index(IEnumerable<Source> additions) =>
            additions.OrderBy(s => s.Id.Value, StringComparer.Ordinal)
                .SelectMany(s => s.Parents!.Value.Select(index => (index, source: s)))
                .GroupBy(pair => pair.index)
                .ToDictionary(group => group.Key, group => group.ToDictionary(pair => pair.source.Id, pair => pair.source));

        var left = Index(before);
        var right = Index(after);
        var prefix = CatalogAddition.SourcePrefix(host);
        return (a, b, path, oldParent, newParent) =>
        {
            var oldRules = left.GetValueOrDefault(a ?? -1);
            var newRules = right.GetValueOrDefault(b ?? -1);
            if (oldRules is not null)
                foreach (var rule in oldRules.Values)
                {
                    var current = newRules?.GetValueOrDefault(rule.Id);
                    if (current is null) Report(rule, oldParent, path, added: false);
                    else if (oldParent != newParent)
                    {
                        // A pinned parent or the mount of a whole source can change
                        // without affecting its members' occurrence IDs.
                        foreach (var pair in rule.Nodes[0].Children.Join(current.Nodes[0].Children,
                            e => e.Segment, e => e.Segment, (x, y) => (x, y), StringComparer.Ordinal))
                        {
                            var declaration = new FieldReference(rule.Id, new(pair.x.FixedId!));
                            result.Add(new(Reference(rule, path, pair.x),
                                DescribeAdded(rule, pair.x, oldParent, oldContracts.GetValueOrDefault(declaration)),
                                DescribeAdded(current, pair.y, newParent, newContracts.GetValueOrDefault(declaration)),
                                declaration));
                        }
                    }
                }
            if (newRules is not null)
                foreach (var rule in newRules.Values)
                    if (oldRules?.ContainsKey(rule.Id) != true) Report(rule, newParent, path, added: true);
        };

        FieldReference Reference(Source rule, string path, Edge edge) =>
            new(rule.Id, new(prefix + (path == "auto:" ? "" : path[5..] + "/") + edge.Segment));

        static Field DescribeAdded(Source rule, Edge edge, FieldReference? parent, Contract? contract)
        {
            var field = Describe(rule.Nodes[edge.Target], parent);
            return contract is not null
                ? field with { UnitId = contract.UnitId, CalculationId = contract.CalculationId } : field;
        }

        void Report(Source rule, FieldReference? parent, string path, bool added)
        {
            foreach (var edge in rule.Nodes[0].Children)
            {
                var reference = Reference(rule, path, edge);
                var declaration = new FieldReference(rule.Id, new(edge.FixedId!));
                var contract = (added ? newContracts : oldContracts).GetValueOrDefault(declaration);
                var field = DescribeAdded(rule, edge, parent, contract);
                result.Add(added ? new(reference, null, field, declaration) : new(reference, field, null, declaration));
            }
        }
    }
}
