using System.Collections.Immutable;

namespace Immutive.StructuralView.Engine;

internal sealed partial class FieldCatalog<TSource>
{
    // Set before publishing the first object mount. A changed evaluator, additional
    // mount or mapped source has its own catalog and uses the general compiler.
    private sealed record ObjectMount(CatalogId Source, FieldReference? Parent,
        ImmutableArray<CatalogPlan<TSource>.Step> Path, PathSegment.Member Member);
    private ObjectMount? objectMount;

    // A selection of direct additions has no collection bindings. Its physical
    // path is already known at the point of attachment. The full evaluator still
    // owns null handling, comparison rules, input sharing and the namespace node.
    internal PreparedFieldSelection<TSource> PrepareView(FieldSelection[] selections)
    {
        if (objectMount is not { } mount || selections.Length == 0) return Prepare(selections);
        foreach (var selection in selections)
            if (selection.Reference.CatalogId != mount.Source || selection.ElementSelectors.Count != 0)
                return Prepare(selections);

        var definitions = new Dictionary<string, CatalogPlan<TSource>.Definition>(selections.Length, StringComparer.Ordinal);
        var fields = new FieldDefinition[selections.Length];
        var prefix = CatalogPlan<TSource>.NamespacePrefix(mount.Source);
        var path = mount.Path.Add(new(mount.Member.Id, null, CatalogKind.Object, null));
        for (int i = 0; i < selections.Length; i++)
        {
            var field = selections[i].RequireScalar(this);
            if (field.Parent != mount.Parent || field.MemberId is not { } name) return Prepare(selections);
            var id = prefix + field.Reference.FieldId.Value;
            if (!definitions.TryAdd(id, new(id, field.ValueType!, path.Add(new(name, null, CatalogKind.Scalar, null)),
                field.Variant))) return Prepare(selections);
            fields[i] = field;
        }
        var direct = new CatalogPlan<TSource>(definitions, new(StringComparer.Ordinal), InspectStructure);
        direct.SetSelectionOwner(declaration!.Owner);
        var subset = new FieldCatalog<TSource>(Id, fields, new() { [mount.Source] = prefix }, direct, structure);
        if (mount.Parent is { } parent)
            subset.mountedParents = index =>
            {
                var steps = mount.Path;
                for (var current = RequireField(parent); ; current = RequireField(current.Parent))
                {
                    index.Add(steps, current);
                    if (current.Parent is null) break;
                    steps = steps.RemoveAt(steps.Length - 1);
                }
            };
        declaration.Origins.Add(direct.SelectionRoot.Path, subset);
        return new(subset, selections);
    }
}
