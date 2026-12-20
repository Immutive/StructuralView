using System.Collections.Immutable;
using static Immutive.StructuralView.Engine.FieldPathEncoding;

namespace Immutive.StructuralView.Engine;

// Metadata comes from the effective bound plan, not a second evaluator.
internal enum CatalogKind { Unsupported, Omitted, Scalar, Object, Sequence, KeyedSequence, Map, Set }
internal sealed record CatalogMember(PathSegment.Member Identity, Func<CatalogShape> Shape, string? FieldId = null,
    Func<object, object?>? Read = null);
internal sealed record CatalogShape(Type Type, CatalogKind Kind,
    IReadOnlyList<CatalogMember>? Members = null, Type? KeyType = null, Func<CatalogShape>? Element = null,
    string? KeyPolicyId = null, CatalogVariantDescriptor? Variant = null, StructureFieldContract? ScalarContract = null,
    Func<object, IEnumerable<(PathSegment Segment, object? Value)>>? Rows = null);

// A numeric category is not a promise that a particular rounding or
// formatting operation is supported (for example, Complex and BigInteger).
// Use CLR type identity, not names or TypeCode (which also classifies enums).
internal static class CatalogNumericType
{
    internal static bool IsNumeric(Type type)
    {
        type=Nullable.GetUnderlyingType(type)??type;
        return type==typeof(sbyte)||type==typeof(byte)||
            type==typeof(short)||type==typeof(ushort)||
            type==typeof(int)||type==typeof(uint)||
            type==typeof(long)||type==typeof(ulong)||
            type==typeof(nint)||type==typeof(nuint)||
            type==typeof(Int128)||type==typeof(UInt128)||
            type==typeof(Half)||type==typeof(float)||type==typeof(double)||
            type==typeof(decimal)||type==typeof(System.Numerics.BigInteger)||
            type==typeof(System.Numerics.Complex);
    }
}

internal enum CatalogStatus { Present, Missing, NullAncestor }
// A map key and its value can share a domain path; role disambiguates them.
internal readonly record struct CatalogResult(CatalogStatus Status, StructurePath Path, StructureNode? Node, bool IsMapKey = false);

internal sealed class CatalogPlan<TSource>
{
    internal abstract record Binding(string Scope)
    {
        internal sealed record All(string Scope) : Binding(Scope);
        internal sealed record ByIndex(string Scope, int Index) : Binding(Scope);
        internal sealed record Filter(string Scope, string Field, Type ValueType,
            Func<object?, bool> Test, PresentationContext? Context = null,
            PresentationConfiguration? Configuration = null) : Binding(Scope);
        internal sealed record ByKey(string Scope, Type KeyType, object? Key) : Binding(Scope);
    }
    internal sealed record Step(string? Member, string? Scope, CatalogKind Kind, Type? KeyType, bool MapKey = false);
    internal sealed record Definition(string Id, Type Type, ImmutableArray<Step> Steps,
        CatalogVariantDescriptor? Variant=null, IInspectionEquality? Policy=null)
    {
        internal Type BasicType => Variant?.BasicType??Type;
    }

    // Unlike leaf-derived metadata this includes empty groups and repeated
    // scopes with no scalar descendants. Root metadata is retained internally.
    internal sealed record GroupDefinition(string Id,Type Type,CatalogKind Kind,
        ImmutableArray<Step> Steps, FieldRepetition? Repetition = null)
    {
        internal Type? KeyType => Repetition?.KeyType;
        internal Type? ElementType => Repetition?.ElementType;
    }

    private readonly Dictionary<string, Definition> fields;
    private readonly Dictionary<string, GroupDefinition> groups;
    private readonly Func<TSource,StructureNode> inspect;
    private readonly Definition[] policyFields = [];
    // Complete declarations always use the same graph, regardless of size or
    // recursion. A flat plan is compiled only for a finite set of selected paths.
    internal CatalogPlan(CatalogShape root, Func<TSource, StructureNode> inspect, CatalogMetadata metadata,
        IReadOnlyDictionary<string, string>? fixedIds = null)
    {
        this.inspect = inspect;
        fields = new(StringComparer.Ordinal);
        groups = new(StringComparer.Ordinal);
        metadata.Graph = new(metadata.Id, root, fixedIds);
    }

    internal static CatalogPlan<TSource> Compile(CatalogShape selected,
        Func<TSource, StructureNode> inspect, CatalogMetadata metadata)
    {
        var result = new CatalogPlan<TSource>(new(StringComparer.Ordinal), new(StringComparer.Ordinal), inspect);
        result.Visit(selected, "", [], metadata);
        return result;
    }

    internal Func<TSource, StructureNode> Evaluator => inspect;

    // Placement plans need only the finite route to the mount point. Their
    // evaluator still carries the entire source and its already-bound policies.
    internal CatalogPlan<TSource> WithEvaluator(Func<TSource, StructureNode> evaluate)
        => new(fields, groups, evaluate);

    internal StructureNode InspectStructure(TSource input) => ApplyPoliciesTo(inspect(input));
    internal StructureNode ApplyPoliciesTo(StructureNode node)
        => policyFields.Length == 0 ? node : ApplyPolicies(node, policyFields, 0);

    // Definitions are immutable after Visit. A new catalog needs its own
    // selection marker, even when it shares every definition with the template.
    internal CatalogPlan(CatalogPlan<TSource> template)
    {
        fields = template.fields;
        groups = template.groups;
        inspect = template.inspect;
        policyFields = template.policyFields;
    }

    internal CatalogPlan(Dictionary<string,Definition> fields,Dictionary<string,GroupDefinition> groups,
        Func<TSource,StructureNode> inspect)
    {
        this.fields=fields;
        policyFields = fields.Values.Where(f => f.Policy is not null).ToArray();
        this.groups=groups;
        this.inspect=inspect;
    }

    // A flat set of independent namespaces is the initial composition unit.
    // Qualify both field and repeat-scope IDs; do not use display names or
    // composition order as identity. This encoding is internal, not a public
    // serialized reference format.
    private static string Qualify(string catalogId, string localId)
        => Qualify(new FieldReference(new(catalogId), new(localId)));

    internal static string NamespacePrefix(CatalogId catalog)
        => "catalog:" + Encode(catalog.Value) + "/";

    internal static string Qualify(FieldReference reference)
        => NamespacePrefix(reference.CatalogId) + reference.FieldId.Value;

    // Attach a namespace subtree beneath an existing non-repeated object.
    // Its logical identity is independent of its placement. Repeated parents
    // require an element mapper bound to the existing collection, not a root
    // mapper that searches or copies the collection.
    internal CatalogPlan<TSource> MountGroup(string parentId,string catalogId,CatalogPlan<TSource> extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(catalogId);
        ArgumentNullException.ThrowIfNull(extension);
        if(!groups.TryGetValue(parentId,out var parent)||parent.Kind!=CatalogKind.Object)
            throw new ArgumentException("Unknown or non-object parent.",nameof(parentId));
        if(parent.Steps.Any(step=>step.Scope is not null||step.Member is null))
            throw new ArgumentException("Repeated parents require an element mapper.",nameof(parentId));

        var member=new PathSegment.Member("catalog:"+Encode(catalogId),catalogId);
        var path=parent.Steps.Add(new(member.Id,null,CatalogKind.Object,null));
        // Also check physical identity, including empty groups.
        if(fields.Values.Any(f=>StartsWith(f.Steps,path))||groups.Values.Any(g=>StartsWith(g.Steps,path)))
            throw new ArgumentException("Occupied extension placement.",nameof(catalogId));

        var definitions=new Dictionary<string,Definition>(fields,StringComparer.Ordinal);
        var groupDefinitions=new Dictionary<string,GroupDefinition>(groups,StringComparer.Ordinal);
        ImmutableArray<Step> MountSteps(ImmutableArray<Step> steps)=>path.AddRange(steps.Select(step=>
            step.Scope is {} scope?step with {Scope=Qualify(catalogId,scope)}:step));
        foreach(var definition in extension.fields.Values.OrderBy(f=>f.Id,StringComparer.Ordinal))
        {
            var id=Qualify(catalogId,definition.Id);
            if(groupDefinitions.ContainsKey(id)||!definitions.TryAdd(id,definition with {Id=id,Steps=MountSteps(definition.Steps)}))
                throw new ArgumentException("Duplicate field identity: "+id,nameof(extension));
        }
        foreach(var definition in extension.groups.Values.OrderBy(g=>g.Id,StringComparer.Ordinal))
        {
            var id=Qualify(catalogId,definition.Id);
            if(definitions.ContainsKey(id)||!groupDefinitions.TryAdd(id,definition with {Id=id,Steps=MountSteps(definition.Steps)}))
                throw new ArgumentException("Duplicate group identity: "+id,nameof(extension));
        }

        // Reject reusing a namespace even if its local IDs are disjoint.
        var prefix="catalog:"+Encode(catalogId)+"/";
        if(fields.Keys.Concat(groups.Keys).Any(id=>id.StartsWith(prefix,StringComparison.Ordinal)))
            throw new ArgumentException("Duplicate catalog namespace.",nameof(catalogId));

        return new(definitions, groupDefinitions, GroupEvaluation(inspect, parent.Steps, member, extension.inspect));

        static bool StartsWith(ImmutableArray<Step> candidate,ImmutableArray<Step> prefix)
            =>candidate.Length>=prefix.Length&&candidate.Take(prefix.Length).SequenceEqual(prefix);
    }

    // A mounted object adds a single namespace member. Reuse only a layout
    // derived from the identical declaration, never any input or computed node.
    private sealed class MountLayout(PathSegment.Member member)
    {
        private sealed record LayoutPair(MemberLayout Source, MemberLayout Mounted);
        private LayoutPair? cache;

        internal MemberLayout For(StructureNode.Group group)
        {
            if (group.Layout is not { } source) return new(group.MemberIdentities().Add(member));
            var current = Volatile.Read(ref cache);
            if (ReferenceEquals(current?.Source, source)) return current.Mounted;
            var created = new LayoutPair(source, new(source.Members.Add(member)));
            var found = Interlocked.CompareExchange(ref cache, created, null);
            return ReferenceEquals(found?.Source, source) ? found.Mounted : created.Mounted;
        }
    }

    internal static Func<TSource, StructureNode> GroupEvaluation(Func<TSource, StructureNode> inspect,
        ImmutableArray<Step> steps, PathSegment.Member member, Func<TSource, StructureNode> extra)
    {
        var mounted = new MountLayout(member);
        return input => Attach(inspect(input), 0, input);

        StructureNode Attach(StructureNode node, int depth, TSource input)
        {
            if (node is StructureNode.Scalar { Value: null }) return node;
            if (node is not StructureNode.Group { Kind: GroupKind.Object } group)
                throw new InvalidOperationException("Expected object for catalog placement.");
            if (depth == steps.Length)
                return StructureNode.Group.DeferredObject(group.Segment, mounted.For(group),
                    i => i == group.Children.Count ? extra(input).MountCatalogRoot(member) : group.Children[i],
                    group.DeclaredType!);
            int slot = MemberSlot(group, steps[depth].Member!);
            return StructureNode.Group.DeferredObject(group.Segment, group.Layout ?? new(group.MemberIdentities()),
                i => i == slot ? Attach(group.Children[i], depth + 1, input) : group.Children[i], group.DeclaredType!);
        }
    }

    // Element views use the collection producer's existing source slots.
    // Never locate an element by enumerating the source a second time.
    internal CatalogPlan<TSource> MountElement<TElement>(string scopeId,string catalogId,
        CatalogPlan<TElement> extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scopeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(catalogId);
        ArgumentNullException.ThrowIfNull(extension);
        if(!groups.TryGetValue(scopeId,out var scope)||
            scope.Kind is not (CatalogKind.Sequence or CatalogKind.KeyedSequence or CatalogKind.Map or CatalogKind.Set)||
            scope.ElementType!=typeof(TElement))
            throw new ArgumentException("Incompatible element scope.",nameof(scopeId));
        var elementPath=scope.Steps.Add(new(null,scopeId,scope.Kind,scope.KeyType));
        if(!groups.Values.Any(g=>g.Kind==CatalogKind.Object&&g.Steps.SequenceEqual(elementPath)))
            throw new ArgumentException("Element must be an object.",nameof(scopeId));
        var member=new PathSegment.Member("catalog:"+Encode(catalogId),catalogId);
        var prefix=elementPath.Add(new(member.Id,null,CatalogKind.Object,null));
        bool Occupied(ImmutableArray<Step> steps)=>steps.Length>=prefix.Length&&steps.Take(prefix.Length).SequenceEqual(prefix);
        if(fields.Values.Any(f=>Occupied(f.Steps))||groups.Values.Any(g=>Occupied(g.Steps)))
            throw new ArgumentException("Occupied extension placement.",nameof(catalogId));
        string namespacePrefix="catalog:"+Encode(catalogId)+"/";
        if(fields.Keys.Concat(groups.Keys).Any(id=>id.StartsWith(namespacePrefix,StringComparison.Ordinal)))
            throw new ArgumentException("Duplicate catalog namespace.",nameof(catalogId));
        var definitions=new Dictionary<string,Definition>(fields,StringComparer.Ordinal);
        var groupDefinitions=new Dictionary<string,GroupDefinition>(groups,StringComparer.Ordinal);
        ImmutableArray<Step> MountSteps(ImmutableArray<CatalogPlan<TElement>.Step> steps)
            =>prefix.AddRange(steps.Select(s=>new Step(s.Member,s.Scope is {} id?Qualify(catalogId,id):null,
                s.Kind,s.KeyType,s.MapKey)));
        foreach(var f in extension.fields.Values)
        {
            string id=Qualify(catalogId,f.Id);
            if(groupDefinitions.ContainsKey(id)||!definitions.TryAdd(id,new(id,f.Type,MountSteps(f.Steps),f.Variant,f.Policy)))
                throw new ArgumentException("Duplicate field identity.");
        }
        foreach(var g in extension.groups.Values)
        {
            string id=Qualify(catalogId,g.Id);
            if(definitions.ContainsKey(id)||!groupDefinitions.TryAdd(id,new(id,g.Type,g.Kind,
                MountSteps(g.Steps),g.Repetition)))
                throw new ArgumentException("Duplicate group identity.");
        }
        return new(definitions, groupDefinitions, ElementEvaluation(inspect, scope.Steps, member, extension.inspect));
    }

    // The same object serves ordinary lazy tree access and the typed all-elements
    // selection. A single key selection never allocates a list of view slots.
    private sealed class ElementView<TElement>(StructureNode.Group group, IElementSlots<TElement> slots,
        PathSegment.Member name, MountLayout layout, Func<TElement, StructureNode> inspect)
        : MountedElements(slots is TypedElements<TElement> { CanProjectView: true } typed
            && ReferenceEquals(typed, group.TypedElements) ? typed : null, name)
    {
        protected override StructureNode ReadView(int index) => inspect(slots.GetElement(index)).MountCatalogRoot(member);

        internal StructureNode Element(int index)
        {
            var element = group.Children[index];
            if (element is StructureNode.Scalar { Value: null }) return element;
            if (element is not StructureNode.Group { Kind: GroupKind.Object } obj)
                throw new InvalidOperationException("Expected an object element.");
            if (Projection is not null && SharedViews() is { } views)
                return obj.AppendSharedView(layout.For(obj), views, index);
            return StructureNode.Group.DeferredObject(obj.Segment, layout.For(obj),
                j => j == obj.Children.Count ? ReadView(index) : obj.Children[j], obj.DeclaredType!);
        }
    }

    internal static Func<TSource, StructureNode> ElementEvaluation<TElement>(Func<TSource, StructureNode> inspect,
        ImmutableArray<Step> steps, PathSegment.Member member, Func<TElement, StructureNode> extra)
    {
        var mounted = new MountLayout(member);
        return input => Attach(inspect(input), 0);

        StructureNode Attach(StructureNode node, int depth)
        {
            if (node is StructureNode.Scalar { Value: null }) return node;
            if (node is not StructureNode.Group group) throw new InvalidOperationException("Catalog shape mismatch.");
            if (depth == steps.Length)
            {
                if (group.GetElementSlots<TElement>() is not { } slots)
                    throw new NotSupportedException("Element source slots are unavailable for this collection plan.");
                var view = new ElementView<TElement>(group, slots, member, mounted, extra);
                return group.AppendElementView(view.Element, view.Projection);
            }
            return Descend(group, depth);
        }

        // Only ancestors of the mounted view need a continuation with the current depth.
        StructureNode Descend(StructureNode.Group group, int depth)
        {
            if (steps[depth].Scope is not null)
            {
                PreparedSelection.ValidateCollection(group, steps[depth]);
                return group.MapElementViews(i => Attach(group.Children[i], depth + 1));
            }
            if (group.Kind != GroupKind.Object) throw new InvalidOperationException("Expected object parent.");
            int slot = MemberSlot(group, steps[depth].Member!);
            return StructureNode.Group.DeferredObject(group.Segment, group.Layout ?? new(group.MemberIdentities()),
                i => i == slot ? Attach(group.Children[i], depth + 1) : group.Children[i], group.DeclaredType!);
        }
    }

    internal static string DirectMember(FieldReference field) => "field:" + Encode(Qualify(field));

    // Only top-level members are rebased. Descendants keep their original
    // relative segments, including element identity and key policies.
    internal CatalogPlan<TSource> MountDirectFields(string parentId, string catalogId,
        CatalogPlan<TSource> extension, params string[] selected)
    {
        if (!groups.TryGetValue(parentId, out var parent) || parent.Kind != CatalogKind.Object ||
            parent.Steps.Any(s => s.Scope is not null || s.Member is null))
            throw new ArgumentException("Expected a non-repeated object parent.");
        // A finite selection may have no selected extension path.
        if (selected.Length == 0) return this;
        var id = new CatalogId(catalogId);
        var names = new Dictionary<string, PathSegment.Member>(StringComparer.Ordinal);
        foreach (var local in selected)
        {
            var steps = extension.fields.TryGetValue(local, out var field) ? field.Steps : extension.groups[local].Steps;
            if (steps.Length != 1 || steps[0].Member is not { } original)
                throw new ArgumentException("Expected a direct member.");
            names.Add(original, new(DirectMember(new(id, new(local))), original));
        }

        var definitions = new Dictionary<string, Definition>(fields, StringComparer.Ordinal);
        var groupDefinitions = new Dictionary<string, GroupDefinition>(groups, StringComparer.Ordinal);
        ImmutableArray<Step> Place(ImmutableArray<Step> steps, PathSegment.Member member)
        {
            var result = parent.Steps.Add(steps[0] with { Member = member.Id });
            return result.AddRange(steps.Skip(1).Select(step => step.Scope is { } scope
                ? step with { Scope = Qualify(catalogId, scope) } : step));
        }
        foreach (var field in extension.fields.Values)
        {
            if (!names.TryGetValue(field.Steps[0].Member!, out var member)) continue;
            var qualified = Qualify(catalogId, field.Id);
            definitions.Add(qualified, field with { Id = qualified, Steps = Place(field.Steps, member) });
        }
        foreach (var group in extension.groups.Values)
        {
            if (group.Steps.IsEmpty || !names.TryGetValue(group.Steps[0].Member!, out var member)) continue;
            var qualified = Qualify(catalogId, group.Id);
            groupDefinitions.Add(qualified, group with { Id = qualified, Steps = Place(group.Steps, member) });
        }

        var mounted = names.ToArray();
        return new(definitions, groupDefinitions, input => Attach(inspect(input), 0,
            new Lazy<StructureNode>(() => extension.inspect(input))));

        StructureNode Attach(StructureNode node, int depth, Lazy<StructureNode> source)
        {
            if (node is StructureNode.Scalar { Value: null }) return node;
            if (node is not StructureNode.Group { Kind: GroupKind.Object } obj)
                throw new InvalidOperationException("Expected object group.");
            var members = obj.MemberIdentities();
            if (depth == parent.Steps.Length)
                return StructureNode.Group.DeferredObject(obj.Segment, members.AddRange(names.Values),
                    i => i < members.Length ? obj.Children[i] : ReadDirect(source.Value, mounted[i - members.Length]),
                    obj.DeclaredType!);
            int slot = obj.FindMember(parent.Steps[depth].Member!);
            return StructureNode.Group.DeferredObject(obj.Segment, members,
                i => i == slot ? Attach(obj.Children[i], depth + 1, source) : obj.Children[i], obj.DeclaredType!);
        }

        static StructureNode ReadDirect(StructureNode source, KeyValuePair<string, PathSegment.Member> placement)
        {
            if (source is not StructureNode.Group { Kind: GroupKind.Object } group)
                throw new InvalidOperationException("Extension mapper must provide a present object.");
            return group.Children[group.FindMember(placement.Key)].MountMember(placement.Value);
        }
    }

    // An independent logical view is a typed input adaptation of the same
    // effective plan. The mapper is invoked by Session.Root only on demand;
    // all field reads, comparisons and projections share that root.
    internal CatalogPlan<TInput> MapSource<TInput>(Func<TInput,TSource> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var definitions=new Dictionary<string,CatalogPlan<TInput>.Definition>(StringComparer.Ordinal);
        static ImmutableArray<CatalogPlan<TInput>.Step> ConvertSteps(ImmutableArray<Step> steps)
            =>steps.Select(step=>new CatalogPlan<TInput>.Step(
                step.Member,step.Scope,step.Kind,step.KeyType,step.MapKey)).ToImmutableArray();
        foreach(var definition in fields.Values)
            definitions.Add(definition.Id,new(definition.Id,definition.Type,ConvertSteps(definition.Steps),definition.Variant,definition.Policy));
        var groupDefinitions=new Dictionary<string,CatalogPlan<TInput>.GroupDefinition>(StringComparer.Ordinal);
        foreach(var definition in groups.Values)
            groupDefinitions.Add(definition.Id,new(definition.Id,definition.Type,definition.Kind,
                ConvertSteps(definition.Steps),definition.Repetition));
        return new(definitions,groupDefinitions,input=>inspect(map(input)));
    }

    // Assign stable logical identities before preparing a selection. The
    // physical steps remain unchanged except for repeat-scope references.
    // The mapping is simultaneous, not an alias or a migration table.
    internal CatalogPlan<TSource> BindIds(IReadOnlyDictionary<string,string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if(ids.Count==0)return this;
        var snapshot=new Dictionary<string,string>(ids,StringComparer.Ordinal);
        foreach(var (oldId,newId) in snapshot)
        {
            if(!fields.ContainsKey(oldId)&&!groups.ContainsKey(oldId))
                throw new ArgumentException("Unknown original identity: "+oldId,nameof(ids));
            ArgumentException.ThrowIfNullOrWhiteSpace(newId);
        }
        string Id(string value)=>snapshot.TryGetValue(value,out var mapped)?mapped:value;
        ImmutableArray<Step> Steps(ImmutableArray<Step> steps)=>steps.Select(s=>
            s.Scope is {} scope?s with {Scope=Id(scope)}:s).ToImmutableArray();
        var definitions=new Dictionary<string,Definition>(StringComparer.Ordinal);
        var groupDefinitions=new Dictionary<string,GroupDefinition>(StringComparer.Ordinal);
        foreach(var f in fields.Values)
            definitions.Add(Id(f.Id),f with {Id=Id(f.Id),Steps=Steps(f.Steps)});
        foreach(var g in groups.Values)
        {
            if(definitions.ContainsKey(Id(g.Id)))throw new ArgumentException("Duplicate field or group identity.",nameof(ids));
            groupDefinitions.Add(Id(g.Id),g with {Id=Id(g.Id),Steps=Steps(g.Steps)});
        }
        return new(definitions,groupDefinitions,inspect);
    }

    // Bind explicit per-field metadata to the effective schema without
    // evaluating any source. Return a new plan; existing sessions and
    // selections remain bound to their original owner.
    internal CatalogPlan<TSource> BindVariants(IReadOnlyDictionary<string,CatalogVariantDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        if(descriptors.Count==0)return this;
        var updated=new Dictionary<string,Definition>(fields,StringComparer.Ordinal);
        foreach(var (id,descriptor) in descriptors)
        {
            ArgumentNullException.ThrowIfNull(descriptor);
            if(!updated.TryGetValue(id,out var definition))
                throw new ArgumentException("Unknown variant field: "+id,nameof(descriptors));
            if(definition.Variant is not null)
                throw new ArgumentException("Duplicate variant binding: "+id,nameof(descriptors));
            if(definition.Type!=descriptor.StorageType)
                throw new ArgumentException("Variant storage type mismatch: "+id,nameof(descriptors));
            if(definition.Steps.Length!=0 && definition.Steps[^1].MapKey)
                throw new ArgumentException("Map keys do not accept value variants: "+id,nameof(descriptors));
            updated[id]=definition with {Variant=descriptor};
        }
        return new(updated,groups,inspect);
    }

    // Sessions bind values to the exact plan used to compile field IDs.
    // Arbitrary externally obtained inspection roots cannot be substituted.
    internal sealed class Session(CatalogPlan<TSource> owner,Lazy<StructureNode> root)
    {
        internal CatalogPlan<TSource> Owner=>owner;
        // Field policies apply to logical reads and selected comparisons only.
        // Both roots share a single inspection, including its key index and failures.
        private readonly Lazy<StructureNode> logical = owner.policyFields.Length == 0
            ? root : new(() => ApplyPolicies(root.Value, owner.policyFields, 0));
        internal StructureNode LogicalRoot => logical.Value;

        private Dictionary<StructureNode.Group, Dictionary<Binding.Filter, DeferredInspectionList<bool>>>? filters;

        internal DeferredInspectionList<bool> Matches(StructureNode.Group group, Binding.Filter filter, StructurePath path)
        {
            // Structural equality or hashing here would evaluate the unselected children.
            var cache = LazyInitializer.EnsureInitialized(ref filters,
                static () => new(ReferenceEqualityComparer.Instance));
            lock (cache)
            {
                if (!cache.TryGetValue(group, out var tests)) cache.Add(group, tests = []);
                if (tests.TryGetValue(filter, out var matches)) return matches;
                var steps = Owner.fields[filter.Field].Steps;
                int start = steps.Length - 1;
                while (steps[start].Scope is null) start--;
                // A direct scalar predicate reads the member without constructing a group or display path.
                var predicate = filter.Context is null && steps.Length == start + 2 &&
                    !steps[start].MapKey && steps[start + 1].Member is { } member
                    ? group.TypedElements?.BindPredicate(member, filter.Test) : null;
                matches = new(group.Children.Count, i =>
                    predicate?.Invoke(i) ?? TestElement(group, i, steps, start, filter, path));
                tests.Add(filter, matches);
                return matches;
            }
        }

        private static bool TestElement(StructureNode.Group group, int index, ImmutableArray<Step> steps,
            int start, Binding.Filter filter, StructurePath collectionPath)
        {
            StructureNode node = steps[start].MapKey
                ? StructureNode.Scalar.FromMapKey(group.KeyIdentity(index)) : group.Children[index];
            var path = filter.Context is null ? null : collectionPath.Append(node.Segment);
            for (int i = start + 1; i < steps.Length; i++)
            {
                if (node is StructureNode.Scalar { Value: null }) return false;
                if (node is not StructureNode.Group { Kind: GroupKind.Object } parent)
                    throw new InvalidOperationException("Expected a catalog object.");
                node = parent.Children[MemberSlot(parent, steps[i].Member!)];
                path = path?.Append(node.Segment);
            }
            if (node is not StructureNode.Scalar scalar)
                throw new InvalidOperationException("Expected a scalar predicate field.");
            if (filter.Context is null) return filter.Test(scalar.Value);
            var origin = new ProjectionOrigin(scalar, path!, start == steps.Length - 1 ? group.OriginalPosition(index) : null);
            return filter.Test(ProjectionPresentation.ValueAt(scalar, origin, filter.Context, filter.Configuration?.Rules));
        }
    }

    // A catalog owns its plan. Do not intern this marker across catalog instances,
    // even for identical schemas. It is allocated only for selected trees.
    private PathSegment.Root? selectionRoot;
    // Before publishing a reduced plan, associate its marker with the catalog
    // that owns all independently prepared selections. Never retain the catalog.
    internal void SetSelectionOwner(object owner) => selectionRoot = new(new StructurePath(), owner);
    internal PathSegment.Root SelectionRoot =>
        LazyInitializer.EnsureInitialized(ref selectionRoot, static () => new(new StructurePath()));

    internal Session Open(TSource input)=>new(this,new(()=>inspect(input)));

    // Validate once for the selection. Lazy values and key indexes belong to the input session.
    internal sealed class PreparedBatch
    {
        private readonly CatalogPlan<TSource> owner;
        private readonly PreparedSelection[] selections;
        private readonly Cursor[] cursors;
        private readonly Restriction restriction;
        private readonly bool hasFilter;
        private readonly HashSet<string>? runtimeOverlapFields;

        internal PreparedBatch(CatalogPlan<TSource> owner, IReadOnlyList<PreparedSelection> selections,
            Action<int>? reportOverlap = null)
        {
            ArgumentNullException.ThrowIfNull(selections);
            if (selections.Count == 0) throw new ArgumentException("No selected fields.", nameof(selections));
            this.owner = owner;
            this.selections = new PreparedSelection[selections.Count];
            cursors = new Cursor[selections.Count];
            for (int i = 0; i < cursors.Length; i++)
            {
                this.selections[i] = selections[i];
                cursors[i] = selections[i].CreateCursor(owner);
                foreach (var binding in cursors[i].Bindings)
                    if (binding is Binding.Filter) hasFilter = true;
            }
            restriction = new(cursors);
            if (cursors.Length == 1) return;
            foreach (var group in cursors.Index().GroupBy(c => c.Item.Definition.Id, StringComparer.Ordinal))
            {
                var entries = group.ToArray();
                if (entries.Length < 2) continue;
                if (entries.Any(c => c.Item.Bindings.Any(b => b is Binding.ByKey or Binding.Filter)))
                    (runtimeOverlapFields ??= new(StringComparer.Ordinal)).Add(group.Key);

                // 同じ繰り返しの位置指定または標準キーだけなら、指定を一度ずつ調べる。
                // 入力の比較規則で初めて一致するキーは引き続き ReadCore で検査する。
                if (entries.Length > 2 && entries.All(e => CanIndex(e.Item.Bindings)))
                {
                    var seen = new HashSet<Binding>(entries.Length);
                    foreach (var (index, cursor) in entries)
                        if (!seen.Add(cursor.Bindings[0])) Report(reportOverlap, index);
                    continue;
                }

                for (int i = 1; i < entries.Length; i++)
                    for (int j = 0; j < i; j++)
                        if (Overlaps(entries[i].Item.Bindings, entries[j].Item.Bindings))
                        {
                            Report(reportOverlap, entries[i].Index);
                            break;
                        }
            }

            static void Report(Action<int>? report, int index)
            {
                if (report is null)
                    throw new ArgumentException("Overlapping field selection.", nameof(selections));
                report(index);
            }
        }

        private bool CanIndex(ImmutableArray<Binding> bindings) => bindings is [Binding.ByIndex]
            || bindings is [Binding.ByKey key] && owner.StandardCodec(key.Scope, key.KeyType) is not null;

        private bool Overlaps(ImmutableArray<Binding> left, ImmutableArray<Binding> right)
        {
            // 同じ項目への指定は、検証済みの繰り返しの段数と順序が一致する。
            for (int i = 0; i < left.Length; i++)
                if (!OverlapKnown(left[i], right[i])) return false;
            return true;
        }

        internal EncodedElement ExportSelector(int selection, int index, ElementSelector selector)
        {
            var binding = cursors[selection].Bindings[index];
            var codec = binding is Binding.ByKey key ? owner.StandardCodec(key.Scope, key.KeyType) : null;
            return selector.Export(codec, owner.groups[binding.Scope].Repetition!);
        }

        private bool OverlapKnown(Binding first, Binding second)
        {
            if (first is Binding.All || second is Binding.All) return true;
            if (first is not Binding.ByKey left || second is not Binding.ByKey right)
                return first.Equals(second);
            // The same field and binding depth already imply the same scope and key type.
            if (ReferenceEquals(left.Key, right.Key)) return true;
            // Preserve duplicate detection for standard, value-based saved keys.
            // Other key types (e.g. DateTimeOffset) can compare equal by default
            // but designate distinct entries. Resolve them against the actual index.
            return owner.StandardCodec(left.Scope, left.KeyType) is not null && Equals(left.Key, right.Key);
        }

        internal IEnumerable<(int SelectionIndex, CatalogResult Result)> Read(Session input, Session? other = null)
        {
            owner.RequireOwner(input);
            if (other is not null) owner.RequireOwner(other);
            return ReadCore(input, hasFilter ? other : null);
        }

        private IEnumerable<(int SelectionIndex, CatalogResult Result)> ReadCore(Session input, Session? other)
        {
            // Distinct requests can resolve to the same actual key under the input comparer.
            // Missing keys have only a parent path, so never coalesce those results.
            HashSet<(string, StructurePath)>? seen = null;
            for (int i = 0; i < selections.Length; i++)
            {
                var cursor = cursors[i];
                if (cursor.Bindings.IsEmpty)
                {
                    // A member-only path produces exactly one result. No element
                    // selector can produce a runtime overlap on this path.
                    var node = input.LogicalRoot;
                    var path = StructurePath.Root;
                    int step = 0;
                    yield return (i, PreparedSelection.ReadMembers(cursor.Definition, ref node, ref path, ref step));
                    continue;
                }
                var id = cursor.Definition.Id;
                bool checkOverlap = runtimeOverlapFields?.Contains(id) == true;
                foreach (var result in selections[i].Read(input, other))
                {
                    if (checkOverlap && result.Status == CatalogStatus.Present && !(seen ??= []).Add((id, result.Path)))
                        throw new ArgumentException("Overlapping field selection.");
                    yield return (i, result);
                }
            }
        }

        private StructureNode Select(Session current, Session? other)
            => restriction.Apply(current.LogicalRoot, hasFilter ? new(current, other, StructurePath.Root) : null)
                .WithEquivalentSegment(owner.SelectionRoot);

        internal StructureNode InspectStructure(Session input)
        {
            owner.RequireOwner(input);
            return Select(input, null);
        }

        internal Comparison CompareStructure(Session before, Session after)
        {
            owner.RequireOwner(before);
            owner.RequireOwner(after);
            bool shared = ReferenceEquals(before, after);
            var left = Defer(before, hasFilter ? after : null);
            return new(left, shared ? left : Defer(after, hasFilter ? before : null), shared);
        }

        // 値の列と同様に、反対側の判定に依存する条件がある場合だけ両入力が必要。
        private Func<StructureNode> Defer(Session current, Session? other) => () => Select(current, other);
    }

    internal sealed record Cursor(Definition Definition,ImmutableArray<Binding> Bindings,int StepIndex=0,int BindingIndex=0)
    {
        internal bool Complete=>StepIndex==Definition.Steps.Length;
        internal Step Step=>Definition.Steps[StepIndex];
        internal Binding Binding=>Bindings[BindingIndex];
        internal Cursor Next(bool repeated)=>this with
        {
            StepIndex=StepIndex+1,BindingIndex=BindingIndex+(repeated?1:0)
        };
    }

    // Test against the original groups on both sides. Never evaluate the opposite
    // restricted tree here: its selection depends on this side in exactly the same way.
    private sealed record FilterContext(Session Current, Session? Other, StructurePath Path)
    {
        internal FilterContext? Descend(PathSegment segment, Cursor[] next)
        {
            foreach (var cursor in next)
                for (int i = cursor.BindingIndex; i < cursor.Bindings.Length; i++)
                    if (cursor.Bindings[i] is Binding.Filter)
                        return this with { Path = Path.Append(segment) };
            return null;
        }

        internal IEnumerable<int> MatchingSlots(StructureNode.Group group, Binding.Filter filter, bool keysOnly)
        {
            var matches = Matcher(group, filter, keysOnly);
            for (int i = 0; i < group.Children.Count; i++)
                if (matches(i)) yield return i;
        }

        // 比較の片側の値一覧にもツリーと同じ要素の選択条件を使う。
        // 判定済みの値と例外は左右それぞれのセッションで共有する。
        internal Predicate<int> Matcher(StructureNode.Group group, Binding.Filter filter, bool keysOnly)
        {
            // 各入力の判定が別の入力のキーを保持しないようにする。
            // 元の値の条件にパスは不要。表示条件はそれぞれの実際の位置で評価する。
            bool display = filter.Context is not null;
            var current = Current.Matches(group, filter, display ? Path : StructurePath.Root);
            var ignored = keysOnly ? CollectionPolicyChange.ValueEquality : CollectionPolicyChange.None;
            if (Other is null || !Other.LogicalRoot.TryGetNode(Path, out var node, display, out var peerPath) ||
                node is not StructureNode.Group peer || (group.GetPolicyChanges(peer) & ~ignored) != CollectionPolicyChange.None)
                return i => current[i];

            var other = Other.Matches(peer, filter, peerPath);
            return i =>
            {
                if (current[i]) return true;
                int matched = group.FindPeerSlot(i, peer);
                return matched >= 0 && other[matched];
            };
        }
    }

    // The member paths are shared by every element of an All selection. Only bind
    // slots against the current object. Values and filter state belong to each element.
    private sealed class Restriction
    {
        private readonly Cursor[] cursors;
        private readonly Dictionary<string, Restriction>? members;
        private readonly bool complete;
        private readonly Restriction? singleChild;
        private MemberLayout? singleLayout;

        // Reuse declaration metadata across elements. A different member instance
        // can carry different display metadata even if its ID is identical.
        private MemberLayout SingleLayout(PathSegment.Member member)
        {
            var cached = Volatile.Read(ref singleLayout);
            if (cached is null)
            {
                var created = new MemberLayout([member]);
                cached = Interlocked.CompareExchange(ref singleLayout, created, null) ?? created;
            }
            return ReferenceEquals(cached.Members[0], member) ? cached : new([member]);
        }

        internal Restriction(Cursor[] cursors)
        {
            this.cursors = cursors;
            complete = cursors.Any(c => c.Complete);
            if (complete) return;
            if (cursors.Length == 1)
            {
                var cursor = cursors[0];
                if (!cursor.Step.MapKey)
                    singleChild = new([cursor.Next(cursor.Step.Member is null)]);
                return;
            }
            if (cursors[0].Step.Member is not null)
                members = cursors.GroupBy(c => c.Step.Member!, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => new Restriction(g.Select(c => c.Next(false)).ToArray()), StringComparer.Ordinal);
        }

        internal StructureNode Apply(StructureNode node, FilterContext? context, bool sharedView = false)
        {
            if (complete)
            {
                if (cursors.Length != 1) throw new ArgumentException("Duplicate or conflicting runtime selection.");
                return node;
            }
            if (node is not StructureNode.Group group)
            {
                if (node is StructureNode.Scalar { Value: null }) return node;
                throw new InvalidOperationException("Catalog shape mismatch.");
            }
            if (cursors[0].Step.Member is null)
                return RestrictElements(group, cursors, context, singleChild);
            if (group.Kind != GroupKind.Object) throw new InvalidOperationException("Expected a catalog object.");

            if (singleChild is { } child)
            {
                int slot = MemberSlot(group, cursors[0].Step.Member!);
                var member = group.MemberIdentity(slot);
                var layout = group.Layout is { Members.Length: 1 } original ? original : SingleLayout(member);
                if (child.complete)
                    return group.Children.Count == 1 ? group : sharedView
                        ? ProjectSharedMember(group, layout, slot)
                        : group.SelectMember(slot, layout);
                return SelectChild(group, context, slot, member, layout, child);
            }
            return SelectChildren(group, context, sharedView);
        }

        // Avoid allocating a closure for every ordinary selection in Apply.
        private static StructureNode ProjectSharedMember(StructureNode.Group group, MemberLayout layout, int slot)
            => group.ProjectMembers(layout, _ => group.Children[slot]);

        private static StructureNode SelectChild(StructureNode.Group group, FilterContext? context, int slot,
            PathSegment.Member member, MemberLayout layout, Restriction child)
        {
            StructureNode Select(int _) => child.Apply(group.Children[slot],
                context?.Descend(member, child.cursors), group.HasSharedView);
            return group.HasSharedView ? group.ProjectMembers(layout, Select)
                : StructureNode.Group.DeferredObject(group.Segment, layout, Select, group.DeclaredType!);
        }

        // Only bind slots for the exact same declaration. Neither the input nor
        // any per-evaluation filters are part of this cached projection.
        private sealed record MemberPlan(MemberLayout Source, MemberLayout Selected, int[] Slots, Restriction[] Children);
        private MemberPlan? projection;

        private MemberPlan BindMembers(MemberLayout layout)
        {
            var current = Volatile.Read(ref projection);
            if (ReferenceEquals(current?.Source, layout)) return current;
            var slots = new int[members!.Count];
            var children = new Restriction[slots.Length];
            int count = 0;
            for (int i = 0; i < layout.Members.Length; i++)
            {
                if (!members.TryGetValue(layout.Members[i].Id, out var next)) continue;
                children[count] = next;
                slots[count++] = i;
            }
            if (count != slots.Length) throw new InvalidOperationException("Catalog member missing from bound inspection.");
            var selected = count == layout.Members.Length ? layout : new MemberLayout([.. slots.Select(i => layout.Members[i])]);
            var created = new MemberPlan(layout, selected, slots, children);
            var existing = Interlocked.CompareExchange(ref projection, created, null);
            return ReferenceEquals(existing?.Source, layout) ? existing : created;
        }

        private StructureNode SelectChildren(StructureNode.Group group, FilterContext? context, bool sharedView)
        {
            if (group.Layout is not { } layout) return SelectUnbound(group, context);
            var plan = BindMembers(layout);
            if (sharedView) return plan.Selected == layout ? group
                : group.ProjectMembers(plan.Selected, i => group.Children[plan.Slots[i]]);
            StructureNode Select(int i)
            {
                var next = plan.Children[i];
                return next.Apply(group.Children[plan.Slots[i]],
                    context?.Descend(plan.Selected.Members[i], next.cursors), group.HasSharedView);
            }
            return group.HasSharedView ? group.ProjectMembers(plan.Selected, Select)
                : StructureNode.Group.DeferredObject(group.Segment, plan.Selected, Select, group.DeclaredType!);
        }

        private StructureNode SelectUnbound(StructureNode.Group group, FilterContext? context)
        {
            var slots = new int[members!.Count];
            int count = 0;
            for (int i = 0; i < group.Children.Count; i++)
                if (members.ContainsKey(group.MemberIdentity(i).Id)) slots[count++] = i;
            if (count != slots.Length) throw new InvalidOperationException("Catalog member missing from bound inspection.");
            return group.SelectMembers(slots, i =>
            {
                var identity = group.MemberIdentity(i);
                var next = members[identity.Id];
                return next.Apply(group.Children[i], context?.Descend(identity, next.cursors));
            });
        }

        internal StructureNode Element(StructureNode.Group group, int index, FilterContext? context)
        {
            var child = group.Children[index];
            return Apply(child, context?.Descend(child.Segment, cursors));
        }
    }

    private static StructureNode RestrictElements(StructureNode.Group group, Cursor[] cursors,
        FilterContext? context, Restriction? singleChild)
    {
        foreach (var cursor in cursors) PreparedSelection.ValidateCollection(group, cursor.Step);
        // With a uniform selection of direct scalar members, original positions
        // and key matches still address the same typed member slots on every element.
        ITypedElements? selectedElements = null;
        if (group.TypedElements is { } typed && cursors.All(c => c.Binding is Binding.All &&
            !c.Step.MapKey && c.StepIndex + 2 == c.Definition.Steps.Length &&
            c.Definition.Steps[^1].Member is not null))
            selectedElements = typed.SelectMembers(Array.ConvertAll(cursors, c => c.Definition.Steps[^1].Member!));

        else if (group.TypedElements is MountedElements mounted && SelectsView(cursors, mounted.Name))
            selectedElements = mounted.SelectView(Array.ConvertAll(cursors, c => c.Definition.Steps[^1].Member!),
                group.Children.Count);

        static bool SelectsView(Cursor[] requests, string name)
        {
            foreach (var c in requests)
                if (c.Binding is not Binding.All || c.Step.MapKey || c.StepIndex + 3 != c.Definition.Steps.Length ||
                    c.Definition.Steps[^2].Member != name || c.Definition.Steps[^1].Member is null) return false;
            return true;
        }

        // One request has no overlapping ranges to group or sort. Its
        // continuation is reusable even when each input matches different slots.
        if (cursors.Length == 1)
        {
            var binding = cursors[0].Binding;
            int[]? matches = binding switch
            {
                Binding.All => null,
                Binding.Filter filter => context!.MatchingSlots(group, filter, cursors[0].Step.MapKey).ToArray(),
                _ => FindSlot(binding) is >= 0 and var index ? [index] : []
            };
            return group.SelectElements(matches, i => Select(i, singleChild), cursors[0].Step.MapKey, selectedElements);
        }

        int FindSlot(Binding binding) => binding switch
        {
            Binding.ByKey key => group.FindKey(key.Key),
            Binding.ByIndex position => group.FindPosition(position.Index),
            _ => -1
        };

        var keysOnly = cursors.All(c => c.Step.MapKey);
        var all = cursors.Where(c => c.Binding is Binding.All).ToArray();
        var specific=new Dictionary<int,List<Cursor>>();
        void Include(int index, Cursor cursor)
        {
            if (index < 0) return;
            if (!specific.TryGetValue(index, out var selected)) specific.Add(index, selected = []);
            selected.Add(cursor);
        }
        foreach(var cursor in cursors)
        {
            if (cursor.Binding is Binding.Filter filter)
            {
                foreach (int slot in context!.MatchingSlots(group, filter, keysOnly)) Include(slot, cursor);
                continue;
            }
            Include(FindSlot(cursor.Binding), cursor);
        }
        // All-only elements have the same member paths, including in a mixed selection.
        // Keep runtime map-key overlap checks deferred until a matching element exists.
        var common = new Lazy<Restriction?>(() => PrepareElement(all));
        int[]? slots=all.Length!=0?null:specific.Keys.Order().ToArray();
        return group.SelectElements(slots,i=>
        {
            var selection = specific.TryGetValue(i, out var additional)
                ? PrepareElement(all.Concat(additional).ToArray()) : common.Value;
            return Select(i, selection);
        }, keysOnly, selectedElements);

        StructureNode Select(int index, Restriction? selection)
            => selection is null
                ? StructureNode.Scalar.FromMapKey(group.KeyIdentity(index))
                : selection.Element(group, index, context);

        static Restriction? PrepareElement(Cursor[] selected)
        {
            // A map key identifies the value. Keep one child even when both are selected.
            int keys = selected.Count(c => c.Step.MapKey);
            if (keys > 1) throw new ArgumentException("Overlapping map-key selection.");
            if (keys == selected.Length) return null;
            return new(selected.Where(c => !c.Step.MapKey).Select(c => c.Next(true)).ToArray());
        }
    }

    private void RequireOwner(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if(!ReferenceEquals(session.Owner,this))throw new ArgumentException("Selection and input must belong to the same catalog plan.");
    }
    internal IReadOnlyCollection<Definition> Fields => fields.Values;
    internal IReadOnlyCollection<GroupDefinition> Groups => groups.Values;

    internal CatalogPlan<TSource> BindFieldComparers(IReadOnlyDictionary<string,IInspectionEquality> comparers,
        bool replaceExisting = false)
    {
        ArgumentNullException.ThrowIfNull(comparers);
        if (comparers.Count == 0) return this;
        var definitions = new Dictionary<string,Definition>(fields, StringComparer.Ordinal);
        foreach (var (id, policy) in comparers)
        {
            ArgumentNullException.ThrowIfNull(policy);
            if (!definitions.TryGetValue(id, out var field) || field.Type != policy.ValueType ||
                field.Steps.Any(s => s.MapKey))
                throw new ArgumentException("Field value comparer contract mismatch.", nameof(comparers));
            if (field.Policy is not null && !replaceExisting)
                throw new ArgumentException($"Field comparer already bound for '{id}'.", nameof(comparers));
            definitions[id] = field with { Policy = policy };
        }
        return new(definitions, groups, inspect);
    }

    private static StructureNode ApplyPolicies(StructureNode node, Definition[] rules, int depth)
    {
        if (rules.Any(r => r.Steps.Length == depth))
        {
            if (rules.Length != 1 || node is not StructureNode.Scalar scalar || scalar.DeclaredType != rules[0].Type)
                throw new InvalidOperationException("Scalar contract mismatch.");
            return new StructureNode.Scalar(scalar.Segment, scalar.Value, rules[0].Policy!,
                scalar.Formatter, scalar.StandardFormatter);
        }
        if (node is StructureNode.Scalar { Value: null }) return node;
        if (node is not StructureNode.Group group) throw new InvalidOperationException("Expected group.");
        if (group.Kind == GroupKind.Object)
        {
            var byMember = rules.GroupBy(r => r.Steps[depth].Member!, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
            var members = group.MemberIdentities();
            return StructureNode.Group.DeferredObject(group.Segment, members, i =>
                byMember.TryGetValue(members[i].Id, out var selected)
                    ? ApplyPolicies(group.Children[i], selected, depth + 1) : group.Children[i], group.DeclaredType!);
        }
        foreach (var rule in rules) PreparedSelection.ValidateCollection(group, rule.Steps[depth]);
        // A direct element override must also govern alignment. A rule on a
        // descendant does not replace the enclosing collection's value policy.
        var direct = rules.Length == 1 && rules[0].Steps.Length == depth + 1 ? rules[0].Policy : null;
        return group.MapElementViews(i => ApplyPolicies(group.Children[i], rules, depth + 1), direct);
    }

    // Compile field rules once, independently of concrete element indices and keys.
    // This resolver is used only for results of this catalog; it is not a
    // public general-purpose configuration for unrelated inspection roots.
    // A member ID is never empty. Use a single edge for all positions/keys of
    // the same collection. Walking leaf-first avoids allocating or encoding a
    // path string, and never calls a user-supplied key comparer.
    internal sealed class PathIndex<T> where T : class
    {
        private Dictionary<string, PathIndex<T>>? parents;
        private T? value;
        private T? mapKey;

        internal void Add(ImmutableArray<Step> steps, T item)
        {
            var index = this;
            for (int i = steps.Length - 1; i >= 0; i--)
            {
                var id = steps[i].Member ?? string.Empty;
                var edges = index.parents ??= new(StringComparer.Ordinal);
                if (!edges.TryGetValue(id, out var parent)) edges.Add(id, parent = new());
                index = parent;
            }
            ref var slot = ref (!steps.IsEmpty && steps[^1].MapKey ? ref index.mapKey : ref index.value);
            if (slot is not null) throw new ArgumentException("Duplicate catalog path.", nameof(steps));
            slot = item;
        }

        internal T? Find(StructurePath path, bool isMapKey = false)
        {
            var index = this;
            for (var p = path; !p.IsRoot; p = p.Parent!)
            {
                var id = p.LastSegment is PathSegment.Member member ? member.Id : string.Empty;
                if (index.parents is null || !index.parents.TryGetValue(id, out index)) return null;
            }
            return isMapKey ? index.mapKey : index.value;
        }
    }

    internal PresentationConfiguration BindFieldFormatters(
        IReadOnlyDictionary<string,CatalogFieldFormatter> formatters,PresentationConfiguration? defaults=null)
    {
        ArgumentNullException.ThrowIfNull(formatters);
        var rules=defaults?.Rules??PresentationRules.Empty;
        if(rules.FieldFormatter is not null)throw new ArgumentException("Field formatters already bound.",nameof(defaults));
        if(formatters.Count==0)return defaults??PresentationConfiguration.Empty;
        var bound = new PathIndex<CatalogFieldFormatter>();
        foreach(var (id,formatter) in formatters)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if(!fields.TryGetValue(id,out var definition))
                throw new ArgumentException("Unknown formatter field: "+id,nameof(formatters));
            if(definition.Type!=formatter.StorageType||definition.BasicType!=formatter.BasicType||definition.Variant!=formatter.Variant)
                throw new ArgumentException("Field formatter contract mismatch: "+id,nameof(formatters));
            if(definition.Steps.Length!=0&&definition.Steps[^1].MapKey)
                throw new ArgumentException("Map key formatting requires a key rule.",nameof(formatters));
            bound.Add(definition.Steps, formatter);
        }
        return new(rules with {FieldFormatter=(origin,context)=>
        {
            if(origin.Node is not StructureNode.Scalar scalar)return null;
            if (bound.Find(origin.Path) is not { } formatter) return null;
            if(scalar.DeclaredType!=formatter.StorageType)
                throw new InvalidOperationException("Field formatter origin type mismatch.");
            return formatter.Format(scalar.Value,context);
        }});
    }

    private static string Append(string path, string segment) => path.Length == 0 ? segment : path + "/" + segment;
    private void Visit(CatalogShape shape, string path, ImmutableArray<Step> steps,
        CatalogMetadata metadata, FieldReference? parent = null, CatalogMember? origin = null)
    {
        // Descendants keep using the relative inspection IDs, even when this definition is pinned.
        string id = origin?.FieldId ?? "auto:" + path;
        if (origin?.FieldId is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            _ = Utf8.GetByteCount(id);
        }
        if (shape.Kind == CatalogKind.Scalar)
        {
            var variant = shape.Variant ?? CatalogVariantDescriptor.Standard(shape.Type);
            Add(id, shape.Type, steps, variant);
            metadata.Add(id, parent, FieldKind.Scalar, shape.Type, origin?.Identity, variant: variant,
                declaredContract: shape.ScalarContract);
            return;
        }
        if (fields.ContainsKey(id)) throw new ArgumentException("Duplicate field or group identity: " + id);
        if (shape.Kind == CatalogKind.Object)
        {
            groups.Add(id, new(id, shape.Type, shape.Kind, steps));
            var group = steps.IsEmpty ? null : metadata.Add(id, parent, FieldKind.Group, null, origin?.Identity);
            foreach (var member in shape.Members!.OrderBy(m => m.Identity.Id, StringComparer.Ordinal))
            {
                Visit(member.Shape(), Append(path, "m:" + Encode(member.Identity.Id)),
                    steps.Add(new(member.Identity.Id, null, CatalogKind.Object, null)), metadata, group, member);
            }
        }
        else if (shape.Kind is CatalogKind.Sequence or CatalogKind.KeyedSequence or CatalogKind.Map or CatalogKind.Set)
        {
            var element = shape.Element!();
            var repetition = new FieldRepetition(shape.Kind, element.Type, shape.KeyType, shape.KeyPolicyId);
            groups.Add(id, new(id, shape.Type, shape.Kind, steps, repetition));
            var repeat = metadata.Add(id, parent, FieldKind.Repeated, null, origin?.Identity, repetition: repetition);
            if (shape.Kind == CatalogKind.Map)
            {
                string key = "auto:" + Append(path, "k");
                Add(key, shape.KeyType!, steps.Add(new(null, id, shape.Kind, shape.KeyType, true)));
                metadata.Add(key, repeat, FieldKind.Scalar, shape.KeyType, null, mapKey: true);
            }
            if (element.Kind == CatalogKind.Omitted) return;
            Visit(element, Append(path, "e"),
                steps.Add(new(null, id, shape.Kind, shape.KeyType)), metadata, repeat);
        }
        else throw new NotSupportedException("Unsupported catalog shape: " + path);
    }
    private void Add(string id, Type type, ImmutableArray<Step> steps, CatalogVariantDescriptor? variant = null)
    {
        if (groups.ContainsKey(id) || !fields.TryAdd(id, new(id, type, steps, variant)))
            throw new ArgumentException("Duplicate field or group identity: " + id);
    }
    // An ordinary dictionary can also have ResultArray<int> keys.
    internal int CoordinateRank(string scope)
        => groups[scope] is { Kind: CatalogKind.Map, Type.IsArray: true } group
            ? group.Type.GetArrayRank() : 0;

    private CatalogKeyCodec? StandardCodec(string scope, Type type)
        => type == typeof(ResultArray<int>) && CoordinateRank(scope) >= 2
            ? CatalogKeyCodec.Coordinate : CatalogKeyCodec.Standard(type);

    // Persistent references are decoded once, while preparing a plan.
    // A token does not carry a CLR type name or define key equality.
    internal abstract record PersistedBinding(string Scope)
    {
        internal sealed record All(string Scope):PersistedBinding(Scope);
        internal sealed record ByIndex(string Scope,int Index):PersistedBinding(Scope);
        internal sealed record ByToken(string Scope,StructureSelectionKey Token):PersistedBinding(Scope);
    }
    internal PreparedSelection PrepareTokens(string field,IReadOnlyList<PersistedBinding> bindings,
        IReadOnlyDictionary<string,CatalogKeyCodec>? codecs=null)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        if(!fields.TryGetValue(field,out var definition))throw new ArgumentException("Unknown field: "+field);
        var scopes = RepeatSteps(definition, bindings.Count);
        var resolved=new Binding[scopes.Length];
        // Validate every scope and token contract before calling any decoder.
        var decoders=new CatalogKeyCodec?[scopes.Length];
        for(int i=0;i<scopes.Length;i++)
        {
            var step=scopes[i];
            if(bindings[i].Scope!=step.Scope)throw new ArgumentException("Invalid persisted scope.");
            if(bindings[i] is PersistedBinding.All all)
            {
                resolved[i]=new Binding.All(all.Scope);
                continue;
            }
            if(bindings[i] is PersistedBinding.ByIndex index)
            {
                if(step.Kind!=CatalogKind.Sequence||index.Index<0)throw new ArgumentException("Invalid persisted index.");
                resolved[i]=new Binding.ByIndex(index.Scope,index.Index);
                continue;
            }
            if(bindings[i] is not PersistedBinding.ByToken token||step.KeyType is null)
                throw new ArgumentException("Invalid persisted key scope.");
            var codec=codecs is not null && codecs.TryGetValue(token.Scope,out var custom)
                ?custom:StandardCodec(token.Scope, step.KeyType);
            if(codec is null||codec.KeyType!=step.KeyType)
                throw new NotSupportedException("No codec for the declared key type.");
            codec.Validate(token.Token);
            decoders[i]=codec;
        }
        for(int i=0;i<scopes.Length;i++)
            if(decoders[i] is {} codec)
            {
                var token=(PersistedBinding.ByToken)bindings[i];
                resolved[i]=new Binding.ByKey(token.Scope,codec.KeyType,codec.Decode(token.Token));
            }
        return Prepare(definition, scopes, resolved);
    }

    internal PreparedSelection Prepare(string field, params Binding[] bindings)
    {
        if (!fields.TryGetValue(field, out var definition)) throw new ArgumentException("Unknown field: " + field);
        return Prepare(definition, RepeatSteps(definition, bindings.Length), bindings);
    }

    // 復元時のキー検査と選択の準備で、同じ階層の配列を一回だけ作る。
    private static Step[] RepeatSteps(Definition definition, int count)
    {
        var scopes = new Step[count];
        int i = 0;
        foreach (var step in definition.Steps)
        {
            if (step.Scope is null) continue;
            if (i == count) throw new ArgumentException("Incorrect binding count.");
            scopes[i++] = step;
        }
        if (i != count) throw new ArgumentException("Incorrect binding count.");
        return scopes;
    }

    private PreparedSelection Prepare(Definition definition, Step[] scopes, Binding[] bindings)
    {
        for (int i = 0; i < scopes.Length; i++)
        {
            var step = scopes[i];
            var binding = bindings[i];
            if (binding.Scope != step.Scope) throw new ArgumentException("Incorrect binding scope.");
            switch (binding)
            {
                case Binding.All: break;
                case Binding.Filter filter when fields.TryGetValue(filter.Field, out var condition) &&
                    condition.Type == filter.ValueType && condition.Steps.LastOrDefault(s => s.Scope is not null)?.Scope == step.Scope:
                    break;
                case Binding.ByIndex index when step.Kind == CatalogKind.Sequence && index.Index >= 0: break;
                case Binding.ByKey key when step.Kind != CatalogKind.Sequence && key.KeyType == step.KeyType &&
                    (key.Key is null
                        ? step.Kind == CatalogKind.Set && (!key.KeyType.IsValueType || Nullable.GetUnderlyingType(key.KeyType) is not null)
                        : key.KeyType.IsInstanceOfType(key.Key)):
                    if (key.Key is ResultArray<int> coordinate)
                    {
                        int rank = CoordinateRank(key.Scope);
                        if (rank >= 2 && rank != coordinate.Count)
                            throw new ArgumentException("Coordinate dimension does not match the array.");
                    }
                    break;
                default: throw new ArgumentException("Invalid binding.");
            }
        }
        return new(this,definition,bindings.ToImmutableArray());
    }

    private static int MemberSlot(StructureNode.Group group, string id)
    {
        int index = group.FindMember(id);
        return index >= 0 ? index : throw new InvalidOperationException("Catalog member missing from bound inspection.");
    }

    internal sealed class PreparedSelection(CatalogPlan<TSource> owner,Definition definition, ImmutableArray<Binding> bindings)
    {
        internal IEnumerable<CatalogResult> Read(Session session, Session? other = null)
        {
            owner.RequireOwner(session);
            return Visit(session, other, null, StructurePath.Root, 0, 0);
        }

        internal Cursor CreateCursor(CatalogPlan<TSource> expected)
        {
            if(!ReferenceEquals(owner,expected))throw new ArgumentException("Selection belongs to a different catalog plan.");
            return new(definition,bindings);
        }

        internal static void ValidateCollection(StructureNode.Group group, Step step)
        {
            bool compatible = step.Kind switch
            {
                CatalogKind.Sequence => group.Kind == GroupKind.Sequence,
                CatalogKind.KeyedSequence => group.Kind == GroupKind.KeyedSequence,
                CatalogKind.Map => group.Kind is GroupKind.Map or GroupKind.KeyedSequence,
                CatalogKind.Set => group.Kind == GroupKind.Set,
                _ => false
            };
            if (!compatible || group.KeyType != step.KeyType) throw new InvalidOperationException("Collection contract mismatch.");
        }

        internal static CatalogResult ReadMembers(Definition definition, ref StructureNode node, ref StructurePath path, ref int stepIndex)
        {
            while (stepIndex < definition.Steps.Length && definition.Steps[stepIndex].Member is { } member)
            {
                if (node is StructureNode.Scalar { Value: null }) return new(CatalogStatus.NullAncestor, path, null);
                if (node is not StructureNode.Group { Kind: GroupKind.Object } group)
                    throw new InvalidOperationException("Expected object.");
                int slot = MemberSlot(group, member);
                node = group.Children[slot];
                path = path.Append(group.MemberIdentity(slot));
                stepIndex++;
            }
            return new(CatalogStatus.Present, path, node);
        }

        private IEnumerable<CatalogResult> Visit(Session session, Session? other, StructureNode? current, StructurePath path,
            int stepIndex, int bindingIndex)
        {
            var node = current ?? session.LogicalRoot;
            var prefix = ReadMembers(definition, ref node, ref path, ref stepIndex);
            if (stepIndex == definition.Steps.Length || prefix.Status == CatalogStatus.NullAncestor)
            {
                yield return prefix;
                yield break;
            }
            if (node is not StructureNode.Group group)
            {
                if (node is not StructureNode.Scalar { Value: null }) throw new InvalidOperationException("Catalog shape mismatch.");
                yield return new(CatalogStatus.NullAncestor, path, null);
                yield break;
            }
            var step = definition.Steps[stepIndex];
            ValidateCollection(group, step);
            var binding = bindings[bindingIndex];
            // ByIndex can address the selected child directly.
            int start = binding switch
            {
                Binding.ByIndex index => index.Index,
                Binding.ByKey key => group.FindKey(key.Key),
                _ => 0
            };
            if (start < 0)
            {
                yield return new(CatalogStatus.Missing, path, null);
                yield break;
            }
            var matches = binding is Binding.Filter filter
                ? new FilterContext(session, other, path).Matcher(group, filter, step.MapKey) : null;
            bool many = binding is Binding.All or Binding.Filter;
            // Resolve once per collection. Read the cached member node directly,
            // without constructing the element group and two iterators for every match.
            var read = !step.MapKey && stepIndex + 2 == definition.Steps.Length &&
                definition.Steps[stepIndex + 1].Member is { } directMember
                ? group.TypedElements?.BindScalar(directMember) : null;
            bool found = false;
            for (int i = start; i < group.Children.Count; i++)
            {
                if (matches is not null && !matches(i)) continue;
                PathSegment identity = step.Kind == CatalogKind.Sequence ? new PathSegment.Index(i) : group.KeyIdentity(i);
                found = true;
                var childPath = path.Append(identity);
                if (step.MapKey)
                {
                    var key = (PathSegment.Key)identity;
                    yield return new(CatalogStatus.Present, childPath, StructureNode.Scalar.FromMapKey(key), IsMapKey:true);
                }
                else if (read?.Invoke(i) is { } scalar)
                    yield return new(CatalogStatus.Present, childPath.Append(scalar.Segment), scalar);
                else
                    foreach (var result in Visit(session, other, group.Children[i], childPath, stepIndex + 1, bindingIndex + 1))
                        yield return result;
                if (!many) yield break;
            }
            if (!found && !many) yield return new(CatalogStatus.Missing, path, null);
        }
    }
}
