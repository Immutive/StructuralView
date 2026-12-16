using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace Immutive.StructuralView.Engine;

// Shared declaration metadata. Selection owners and evaluation state stay private.
internal sealed record CatalogIndex(Func<FieldReference?, bool> ReachesCycle, Func<FieldReference, FieldDefinition?> Find,
    Func<FieldReference?, IEnumerable<FieldDefinition>> Children);

internal sealed partial class FieldCatalog<TSource>
{
    // One complete declaration serves every catalog size. Compiling selected
    // paths produces a finite execution index, never a second definition model.
    // Neither the declaration nor the compiled plan retains input values.
    private sealed class Declaration
    {
        private readonly Func<HashSet<FieldReference>, FieldCatalog<TSource>> compile;
        private readonly Func<TSource, StructureNode> inspect;
        private readonly Lazy<FieldCatalog<TSource>?> compact;
        internal CatalogIndex Index { get; }

        internal Declaration(CatalogIndex index, Func<HashSet<FieldReference>, FieldCatalog<TSource>> compile,
            Func<TSource, StructureNode> inspect)
        {
            Index = index;
            this.compile = compile;
            this.inspect = inspect;
            compact = new(CompileCompact);
        }

        internal Declaration NewOwner() => new(Index, compile, inspect);
        internal FieldCatalog<TSource>? Compact => compact.Value;
        internal FieldCatalog<TSource> Reduce(HashSet<FieldReference> paths) => compact.Value ?? compile(paths);
        internal FieldCatalog<TSource> Select(HashSet<FieldReference> paths) => compact.Value ?? Own(compile(paths));
        internal StructureNode Inspect(TSource input) => inspect(input);
        internal readonly object Owner = new();
        private ConditionalWeakTable<StructurePath, FieldCatalog<TSource>>? origins;
        internal ConditionalWeakTable<StructurePath, FieldCatalog<TSource>> Origins =>
            LazyInitializer.EnsureInitialized(ref origins, static () => new());

        // This is a cache budget, not a definition or validation mode. The same
        // graph already validated every catalog. Compile its small finite index
        // once, when execution metadata is needed, so Prepare can reuse it.
        private FieldCatalog<TSource>? CompileCompact()
        {
            const int maximumFields = 32;
            if (Index.ReachesCycle(null)) return null;
            var fields = new HashSet<FieldReference>();
            var pending = new Queue<FieldReference?>();
            pending.Enqueue(null);
            while (pending.TryDequeue(out var parent))
                foreach (var field in Index.Children(parent))
                {
                    if (fields.Count == maximumFields) return null;
                    fields.Add(field.Reference);
                    if (field.Kind != FieldKind.Scalar) pending.Enqueue(field.Reference);
                }
            return Own(compile(fields));
        }

        private FieldCatalog<TSource> Own(FieldCatalog<TSource> compiled)
        {
            // A reducer may return another declaration's immutable cached plan.
            // Give this owner its own marker without duplicating the field index.
            var owned = new FieldCatalog<TSource>(compiled);
            owned.Plan.SetSelectionOwner(Owner);
            Origins.Add(owned.Plan.SelectionRoot.Path, owned);
            return owned;
        }
    }

    private readonly Declaration? declaration;
    internal bool SharesDefinitionsWith(FieldCatalog<TSource> other) => declaration is null
        ? ReferenceEquals(index, other.index) : ReferenceEquals(declaration.Index, other.declaration?.Index);

    private FieldCatalog(CatalogId id, Declaration declaration, DefinitionSource structure)
    {
        Id = id;
        this.declaration = declaration;
        this.structure = structure;
    }

    private FieldCatalog<TSource> Reduce(HashSet<FieldReference> paths) => declaration?.Reduce(paths) ?? this;

    private FieldCatalog<TSource> ForEvaluation(HashSet<FieldReference> paths)
    {
        var subset = Reduce(paths);
        return new(Id, subset.Fields, subset.Prefixes, subset.Plan.WithEvaluator(InspectStructure), structure);
    }

    private FieldCatalog<TSource> ForSelection(HashSet<FieldReference> paths)
        => declaration!.Select(paths);

    private FieldCatalog<TSource> ForSelection(FieldSelection[] selections)
    {
        ArgumentNullException.ThrowIfNull(selections);
        if (declaration!.Compact is { } compact) return compact;
        var paths = new HashSet<FieldReference>();
        foreach (var selection in selections)
        {
            ArgumentNullException.ThrowIfNull(selection);
            paths.Add(selection.Reference);
            foreach (var selector in selection.ElementSelectors)
                if (selector.ConditionField is { } field) paths.Add(field);
        }
        return ForSelection(paths);
    }

    private FieldCatalog<TSource> ForRestore(FieldSelectionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (declaration!.Compact is { } compact) return compact;
        var paths = new HashSet<FieldReference>();
        foreach (var saved in snapshot.Selections)
            if (saved?.Reference is { } field) paths.Add(field);
        return ForSelection(paths);
    }

    private FieldCatalog<TInput> MapDeclaration<TInput>(Func<TInput, TSource> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return new(Id, new FieldCatalog<TInput>.Declaration(declaration!.Index,
            paths => Reduce(paths).MapSource(map), input => InspectStructure(map(input))), structure);
    }

    private FieldCatalog<TSource> Configure(FieldReference field,
        Func<FieldCatalog<TSource>, FieldCatalog<TSource>> apply, bool changesEvaluation = false)
    {
        var configured = apply(Reduce([field]));
        var replacement = configured.RequireScalar(field);
        FieldDefinition Replace(FieldDefinition f) => f.Reference == field ? replacement : f;
        var configuredIndex = new CatalogIndex(declaration!.Index.ReachesCycle,
            r => r == field ? replacement : declaration!.Index.Find(r),
            parent => Children(parent).Select(Replace));
        return new(Id, new Declaration(configuredIndex,
            paths => paths.Contains(field) ? apply(Reduce(paths)) : Reduce(paths),
            changesEvaluation ? input => configured.Plan.ApplyPoliciesTo(InspectStructure(input)) : InspectStructure), structure);
    }

    // A validated placement on an uncomposed schema already describes the
    // route for a complete read. Avoid compiling a second, throwaway selection.
    // Chained namespaces and replay after a bulk addition use the general binder.
    private bool CanAttach<TView>(FieldCatalog<TView> extra) =>
        declaration is not null && extra.declaration is not null && structure.SingleSource && extra.structure.SingleSource;

    private PathSegment.Member MountMember(CatalogId owner, FieldReference? parent)
    {
        if (owner == Id) throw new ArgumentException("Duplicate catalog namespace.");
        var name = "catalog:" + FieldPathEncoding.Encode(owner.Value);
        if (Children(parent).Any(f => f.MemberId == name))
            throw new ArgumentException("Occupied extension placement.");
        return new(name, owner.Value);
    }

    private ImmutableArray<CatalogPlan<TSource>.Step> MountRoute(FieldDefinition? scope)
    {
        if (scope is null) return [];
        if (scope.Parent is null) return [new(scope.MemberId, null, CatalogKind.Object, null)];
        var route = ImmutableArray.CreateBuilder<CatalogPlan<TSource>.Step>();
        FieldRepetition? previous = null;
        foreach (var field in Ancestors(scope).Reverse().Append(scope))
        {
            if (previous is not null)
                route.Add(new(null, field.Reference.FieldId.Value, previous.CatalogKind, previous.KeyType));
            else
                route.Add(new(field.MemberId, null, CatalogKind.Object, null));
            previous = field.Repetition;
        }
        return route.DrainToImmutable();
    }

    internal FieldCatalog<TSource> AttachObject(FieldDefinition? parent, FieldCatalog<TSource> extra)
    {
        FieldCatalog<TSource> Mount(FieldCatalog<TSource> host, FieldCatalog<TSource> addition)
            => parent is null ? host.Extend(addition, static x => x)
                : host.ExtendGroupCatalog(parent.Reference, addition);
        if (!CanAttach(extra)) return Mount(this, extra);
        var member = MountMember(extra.Id, parent?.Reference);
        var path = MountRoute(parent);
        var inspect = CatalogPlan<TSource>.GroupEvaluation(InspectStructure, path, member, extra.InspectStructure);
        var attached = ExtendDeclaration(parent?.Reference, extra, Mount, group: true, evaluation: inspect);
        attached.objectMount = new(extra.Id, parent?.Reference, path, member);
        return Then(attached, c => Mount(c, extra));
    }

    internal FieldCatalog<TSource> AttachElements<TElement>(FieldDefinition scope, FieldDefinition element,
        FieldCatalog<TElement> extra)
    {
        FieldCatalog<TSource> Mount(FieldCatalog<TSource> host, FieldCatalog<TElement> addition)
            => host.Extend<TElement, TElement>(scope.Reference, addition, static x => x);
        if (!CanAttach(extra)) return Mount(this, extra);
        var member = MountMember(extra.Id, element.Reference);
        var inspect = CatalogPlan<TSource>.ElementEvaluation<TElement>(InspectStructure, MountRoute(scope), member,
            extra.InspectStructure);
        return Then(ExtendDeclaration(scope.Reference, extra, Mount, evaluation: inspect, element: element.Reference),
            c => Mount(c, extra));
    }

    private FieldCatalog<TSource> ExtendDeclaration<TView>(FieldReference? scope, FieldCatalog<TView> extension,
        Func<FieldCatalog<TSource>, FieldCatalog<TView>, FieldCatalog<TSource>> mount, bool direct = false, bool group = false,
        Func<TSource, StructureNode>? evaluation = null, FieldReference? element = null)
    {
        FieldCatalog<TSource> Combine(HashSet<FieldReference> paths)
        {
            if (scope is not null) paths.Add(scope);
            return mount(Reduce(paths), extension.Reduce(paths));
        }
        // Compile only mount routes. Evaluation still includes the entire base
        // and extension, including every previously bound comparison policy.
        // Direct placement needs each top-level identity, not its descendants.
        evaluation ??= mount(ForEvaluation(scope is null ? [] : [scope]),
            extension.ForEvaluation(direct ? extension.Children(null).Select(f => f.Reference).ToHashSet() : [])).Plan.Evaluator;
        var parent = scope is null || direct || group ? scope : element ?? Reduce([scope]).Fields.Single(f =>
            f.Parent == scope && f.Kind == FieldKind.Group).Reference;
        FieldDefinition Under(FieldDefinition f) => parent is null ? f : f.Under(parent);
        FieldDefinition? Find(FieldReference reference)
        {
            if (TryGetField(reference, out var field)) return field;
            return extension.TryGetField(reference, out field) ? Under(field) : null;
        }
        IEnumerable<FieldDefinition> MountedChildren(FieldReference? group)
        {
            var current = Children(group);
            if (group == parent) return current.Concat(extension.Children(null).Select(Under));
            return group is null ? current : current.Concat(extension.Children(group));
        }
        // Only the mounting path acquires the recursive extension. A sibling
        // of the same CLR type is still finite. Never parse a pinned ID.
        var recursive = IsRecursive || extension.IsRecursive;
        HashSet<FieldReference>? ancestors = null;
        if (extension.IsRecursive && parent is not null)
        {
            ancestors = [parent];
            foreach (var ancestor in GetAncestors(parent)) ancestors.Add(ancestor.Reference);
        }
        bool MountedRecursion(FieldReference? start) => recursive && (start is null ||
            ancestors?.Contains(start) == true || ReachesCycle(start) || extension.ReachesCycle(start));
        var combined = new CatalogIndex(MountedRecursion, Find, MountedChildren);
        return new(Id, new Declaration(combined, Combine, evaluation),
            structure.Attach(extension.structure, parent));
    }
}
