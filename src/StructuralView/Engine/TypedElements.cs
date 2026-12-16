using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;

namespace Immutive.StructuralView.Engine;

internal sealed record ElementMember<TSource>(PathSegment.Member Name, ScalarMetadata? Scalar = null,
    Func<IReadOnlyList<TSource>, IVisitMember<TSource>>? BindMember = null,
    Delegate? Getter = null);

internal sealed record ElementPlan<TSource>(
    Func<TSource, TraversalState, PathSegment, int, StructureNode> InspectElement,
    ElementMember<TSource>[] Members, MemberLayout Layout)
{
    internal bool AllScalar { get; } = Members.All(member => member.Scalar is not null);

    internal int FindKey(MemberInfo? directMember, Delegate? declaredGetter)
    {
        for (int i = 0; i < Members.Length; i++)
        {
            var member = Members[i];
            if (directMember is not null
                ? member.Name.DeclaringType == directMember.DeclaringType &&
                    StringComparer.Ordinal.Equals(member.Name.OriginalName, directMember.Name)
                : declaredGetter is not null && Equals(member.Getter, declaredGetter))
                return i;
        }
        return -1;
    }

    internal Func<TSource, PathSegment, StructureNode> BindKey(TraversalState state, int keySlot)
        => (element, identity) => InspectElement(element, state, identity, keySlot);
}

internal sealed class TypedMember<TSource,TValue> : IVisitMember<TSource>
{
    private readonly ScalarBinding<TValue> plan;
    private IReadOnlyList<TValue>? values;
    private Func<int,TValue>? readValue;
    private readonly int count;
    internal Func<TSource,TValue> Getter { get; }
    private readonly PathSegment.Member field;
    // Use prevalidated key values where alignment already evaluated the getter.
    private bool validated;
    private TValue Read(TSource element, int index) => validated ? values![index] : Getter(element);

    public bool Visit(TSource element, int index, in VisitPath path, IValueVisitor visitor)
        => visitor.Value(path.Field(field), Read(element, index));

    public bool Compare(TSource x, int left, ITypedMember rightMember, TSource y, int right,
        in VisitPath path, IChangeVisitor visitor)
    {
        var a = Read(x, left);
        // Both sides share a getter and comparison policy. Only a validated
        // key needs to read the other side's precomputed value.
        var b = validated ? ((TypedMember<TSource,TValue>)rightMember).values![right] : Getter(y);
        return ScalarBinding<TValue>.PolicyEquals(a, b, plan.Comparer) ||
            visitor.Modified(path.Field(field), a, b);
    }

    private DeferredInspectionList<StructureNode>? nodes;

    internal TypedMember(Func<TSource,TValue> getter,ScalarBinding<TValue> plan,
        PathSegment.Member member,IReadOnlyList<TSource> elements)
    {
        this.plan=plan;
        field=member;
        Getter=getter;
        count=elements.Count;
        readValue=i=>getter(elements[i]);
    }

    // One-shot visitors read the getter directly and need neither retained
    // values nor nodes. Publish the shared list before evaluating any slot.
    private IReadOnlyList<TValue> Values => Volatile.Read(ref values) ?? CreateValues();

    private IReadOnlyList<TValue> CreateValues()
    {
        var read=Volatile.Read(ref readValue);
        // Another reader can publish the owner and release our factory between
        // the first values check and this read. Its owner is then visible here.
        if(read is null) return Volatile.Read(ref values)!;
        var candidate=new DeferredInspectionList<TValue>(count,read);
        var result=Interlocked.CompareExchange(ref values,candidate,null) ?? candidate;
        // The winning list now owns the only needed copy. It releases the
        // input capture when all slots have completed, as before.
        Volatile.Write(ref readValue,null);
        return result;
    }

    private DeferredInspectionList<StructureNode> CreateNodes()
    {
        var candidate=new DeferredInspectionList<StructureNode>(count,
            i=>plan.CreateNode(Values[i],field));
        return Interlocked.CompareExchange(ref nodes,candidate,null) ?? candidate;
    }

    public bool? TryEqual(int index,ITypedMember other,int otherIndex)
        => other is TypedMember<TSource,TValue> typed && ReferenceEquals(plan,typed.plan)
            ? ScalarBinding<TValue>.PolicyEquals(Values[index],typed.Values[otherIndex],plan.Comparer) : null;
    public object? Value(int index)=>Values[index];
    public StructureNode Node(int index)=>(Volatile.Read(ref nodes) ?? CreateNodes())[index];

    // Only called during construction, before this member is published. The
    // validated index already stores the original value at every source slot.
    internal void UseValidatedKeys(IReadOnlyList<TValue> keys)
    {
        values = keys;
        readValue = null;
        validated = true;
    }
}

// When every direct member is scalar, each member can share its typed cache
// across all elements. Their ordinary group nodes are still available on demand.
internal sealed class TypedElements<T> : ITypedElements,IElementSlots<T>,IVisitElements
{
    private readonly IReadOnlyList<T> elements;
    private readonly ElementPlan<T> plan;
    private readonly TraversalState ancestry;
    private IReadOnlyList<ElementMembers>? scalarMembers;
    private readonly IVisitMember<T>[] members;
    private IKeySlots? keys;
    private readonly bool checkReferences;

    private TypedElements(IReadOnlyList<T> elements,ElementPlan<T> plan,TraversalState ancestry)
    {
        this.elements=elements;
        this.plan=plan;
        this.ancestry=ancestry;
        checkReferences=!typeof(T).IsValueType && (typeof(T).IsInterface || ancestry.HasAncestor<T>());
        members = new IVisitMember<T>[plan.Members.Length];
        for (int i = 0; i < members.Length; i++)
            members[i] = plan.Members[i].BindMember!(elements);
    }

    // Validity checks, keys, members and projections can revisit one position.
    // A user indexer must share both its value and any failure across those reads.
    private static IReadOnlyList<T> CaptureElements(IEnumerable<T> source)
    {
        if (source is not IReadOnlyList<T> list) return source.ToArray();
        if (list is T[] or DeferredInspectionList<T> || list.GetType() == typeof(List<T>)) return list;
        return Memoize(list);

        static DeferredInspectionList<T> Memoize(IReadOnlyList<T> items)
            => new(items.Count, i => items[i]);
    }

    internal static StructureNode.Group? TryCreate(ElementPlan<T>? plan,IReadOnlyCollection<T> values,
        TraversalState ancestry,PathSegment segment,Type declaredType)
    {
        if(plan is null || plan.Members.Length==0 || !plan.AllScalar) return null;
        var policies=BclCollectionPolicies.Instance;
        if(policies.SequenceKind(values)!=GroupKind.Sequence ||
            !ReferenceEquals(policies.SequencePolicy(values),EqualityComparer<T>.Default)) return null;
        var elements=CaptureElements(values);
        var storage=new TypedElements<T>(elements,plan,ancestry);
        return StructureNode.Group.DeferredSequence(segment,elements.Count,storage.InspectElement,declaredType,typedElements:storage);
    }

    internal static StructureNode.Group? TryCreateKeyed<K>(ElementPlan<T>? plan,IEnumerable<T> values,
        TraversalState ancestry,PathSegment segment,Type declaredType,Func<T,K> key,
        IEqualityComparer<K> comparer,string? policyId,Func<object?,CultureInfo,string?>? standard,
        Func<object?,CultureInfo,string?>? formatter,IInspectionEquality? valuePolicy,
        MemberInfo? directMember=null,Func<T,K>? declaredGetter=null) where K:notnull
    {
        if(plan is null || plan.Members.Length==0) return null;
        int slot = plan.FindKey(directMember, declaredGetter);
        if (!plan.AllScalar)
        {
            // グループや繰り返しを含む要素は通常のツリーで評価する。
            // キーと取得関数を共有する単一値には、照合時に確定したキーを使う。
            if (slot < 0 || plan.Members[slot].Scalar is not ScalarBinding<K>) return null;
            return InspectionRuntime.InspectConfiguredKeyedSequence(BclCollectionPolicies.Instance,
                values, segment, declaredType, key, comparer, policyId,
                plan.BindKey(ancestry, slot),
                standard, formatter, valuePolicy, deferChildren: true);
        }
        BclCollectionPolicies.Instance.RequireDefaultSequencePolicy(values);
        var elements=CaptureElements(values);
        var storage=new TypedElements<T>(elements,plan,ancestry);
        var policy=InspectionIdentity.CreateTyped(comparer,policyId);
        var sharedKey = slot < 0 ? null : storage.members[slot] as TypedMember<T,K>;
        K ReadKey(int i)
        {
            var element=elements[i];
            if(element is null)throw new ArgumentException("A keyed sequence element cannot be null.");
            var value=sharedKey is null?key(element):sharedKey.Getter(element);
            ArgumentNullException.ThrowIfNull(value);
            return value;
        }
        var slots=new TypedKeySlots<K>(elements.Count,ReadKey,comparer,policy,formatter,standard);
        sharedKey?.UseValidatedKeys(slots.Values);
        storage.keys=slots;
        return StructureNode.Group.DeferredKeyed(segment,storage.keys,
            storage.InspectElement,declaredType,valuePolicy,storage);
    }

    public T GetElement(int slot)=>elements is T[] array ? array[slot] : elements[slot];

    private PathSegment ElementSegment(int index) => keys is null ? new PathSegment.Index(index) : keys.KeyAt(index);
    private bool Valid(T element) => element is not null &&
        (checkReferences ? ancestry.CanEnter(element, true) : ancestry.CanDescend);

    public Func<int,StructureNode?>? BindScalar(string member)
    {
        int slot=plan.Layout.Find(member);
        if(slot<0) return null;
        var reader=members[slot];
        return index=>Valid(elements[index]) ? reader.Node(index) : null;
    }

    public Func<int,bool?>? BindPredicate(string member, Func<object?,bool> test)
    {
        int slot=plan.Layout.Find(member);
        if(slot<0) return null;
        var reader=members[slot];
        return index=>Valid(elements[index]) ? test(reader.Value(index)) : null;
    }

    private ElementMembers CreateMembers(int index)
        => new(ElementSegment(index), MemberNodes.Create(plan.Layout, members, index));

    // Publish one owner for member evaluation before exposing the first element.
    // If a group was requested first, its children already own the slots and
    // scalar traversal must go through them. No additional cache in that case.
    private IReadOnlyList<ElementMembers> MembersForTraversal(bool scalarsOnly)
    {
        if (Volatile.Read(ref scalarMembers) is { } existing) return existing;
        IReadOnlyList<ElementMembers> created = scalarsOnly
            ? new DeferredInspectionList<ElementMembers>(elements.Count, CreateMembers)
            : Array.Empty<ElementMembers>();
        return Interlocked.CompareExchange(ref scalarMembers, created, null) ?? created;
    }

    public ElementMembers? GetScalarMembers(int index)
    {
        // A custom indexer can itself enter the tree. Keep its original evaluation boundary.
        if (elements is DeferredInspectionList<T>) return null;
        var cache = MembersForTraversal(scalarsOnly: true);
        return cache.Count != 0 && Valid(GetElement(index)) ? cache[index] : null;
    }

    public bool Visit(StructureNode.Group group, StructurePath path, IValueVisitor visitor)
    {
        int count = elements.Count;
        for (int index = 0; index < count; index++)
        {
            var element = GetElement(index);
            if (!Valid(element))
            {
                var child = group.Children[index];
                if (!StructureVisits.Walk(child, path.Append(child.Segment), visitor)) return false;
                continue;
            }
            var location = new VisitPath(path, index, keys);
            if (!visitor.Enter(location, GroupKind.Object)) return false;
            foreach (var member in members)
                if (!member.Visit(element, index, location, visitor)) return false;
            if (!visitor.Leave(location, GroupKind.Object)) return false;
        }
        return true;
    }

    private StructureNode InspectElement(int index)
    {
        var value=elements[index];
        if (!Valid(value)) return plan.InspectElement(value, ancestry, ElementSegment(index), -1);
        var cache = MembersForTraversal(scalarsOnly: false);
        var element = cache.Count == 0 ? CreateMembers(index) : cache[index];
        return StructureNode.Group.DeferredObject(element, plan.Layout, typeof(T));
    }

    public IElementComparison? BindComparison(ITypedElements other,StructurePath path,int count,
        Func<int,(int Before,int After)>? match=null)
        => other is TypedElements<T> typed && ReferenceEquals(plan.Members,typed.plan.Members)
            ? new MemberComparison(this,typed,path,count,match) : null;

    public ITypedElements? SelectMembers(string[] ids)
    {
        var slots = Array.ConvertAll(ids, plan.Layout.Find);
        Array.Sort(slots);
        if (slots.Length == 0 || slots[0] < 0) return null;
        for (int i = 1; i < slots.Length; i++)
            if (slots[i] == slots[i - 1]) return null;
        return slots.Length == plan.Members.Length ? this : new SelectedMembers(this, slots);
    }

    private sealed class SelectedMembers(TypedElements<T> source, int[] slots) : ITypedElements
    {
        private readonly TypedElements<T> elements = source;
        private readonly int[] memberSlots = slots;

        public IElementComparison? BindComparison(ITypedElements other, StructurePath path, int count,
            Func<int, (int Before, int After)>? match = null)
            => other is SelectedMembers right && ReferenceEquals(elements.plan.Members, right.elements.plan.Members)
                && memberSlots.AsSpan().SequenceEqual(right.memberSlots)
                ? new MemberComparison(elements, right.elements, path, count, match, memberSlots) : null;
    }

    private sealed class MemberComparison : IMemberComparison
    {
        private readonly TypedElements<T> before,after;
        private readonly int count;
        private readonly Func<int,(int Before,int After)>? match;
        private DeferredInspectionList<Change?>[]? changes;
        private readonly ImmutableArray<int> order;

        // Reuse only the last changed element. Concurrent readers may miss this hint
        // but never share paths between different elements or invoke key comparers.
        private StructurePath? lastElementPath;

        private StructurePath ElementPath(StructurePath path, int index)
        {
            var previous = Volatile.Read(ref lastElementPath);
            PathSegment segment;
            if (after.keys is { } keys)
            {
                segment = keys.KeyAt(index);
                if (previous is not null && ReferenceEquals(previous.LastSegment, segment)) return previous;
            }
            else
            {
                if (previous?.LastSegment is PathSegment.Index position && position.Position == index) return previous;
                segment = new PathSegment.Index(index);
            }
            var current = path.Append(segment);
            Volatile.Write(ref lastElementPath, current);
            return current;
        }

        internal MemberComparison(TypedElements<T> before,TypedElements<T> after,StructurePath path,int count,
            Func<int,(int Before,int After)>? match, int[]? selection = null)
        {
            this.before=before;
            this.after=after;
            this.count=count;
            this.match=match;
            prefix=path;
            selected=selection;
            // MemberIndex addresses the selected object in declaration order.
            // Member reads still address the original, shared value slots.
            order = selection is null ? before.plan.Layout.Order
                : new MemberLayout([.. selection.Select(i => before.plan.Members[i].Name)]).Order;
        }

        private DeferredInspectionList<Change?>[] CreateChanges()
        {
            var candidate = order.Select(slot =>
            {
                int member = selected?[slot] ?? slot;
                var left = before.members[member];
                var right = after.members[member];
                return new DeferredInspectionList<Change?>(count, index =>
                {
                    var (b, a) = Pair(index);
                    var equal = left.TryEqual(b, right, a)
                        ?? throw new InvalidOperationException("Inconsistent bound scalar plans.");
                    return equal ? null : new Change.Modified(ElementPath(prefix,a)
                        .Append(after.plan.Members[member].Name), left.Node(b), right.Node(a));
                });
            }).ToArray();
            return Interlocked.CompareExchange(ref changes,candidate,null) ?? candidate;
        }

        private readonly StructurePath prefix;
        private readonly int[]? selected;

        public bool? TryVisit(int index, IChangeVisitor visitor)
        {
            if (index >= count) return null;
            var (b,a) = Pair(index);
            if (b < 0 || a < 0) return null;
            var left = before.GetElement(b);
            if (!before.Valid(left)) return null;
            var right = after.GetElement(a);
            if (!after.Valid(right)) return null;
            var location = new VisitPath(prefix, a, after.keys);
            foreach (int slot in order)
            {
                int memberSlot = selected?[slot] ?? slot;
                if (!before.members[memberSlot].Compare(left, b, after.members[memberSlot],
                    right, a, location, visitor)) return false;
            }
            return true;
        }

        public int MemberCount=>order.Length;
        public int MemberIndex(int orderedMember)=>order[orderedMember];
        private (int Before,int After) Pair(int index)=>match?.Invoke(index) ?? (index,index);
        public bool SupportsElement(int index)
        {
            if(index>=count)return false;
            var (b,a)=Pair(index);
            return b>=0 && a>=0 && before.Valid(before.elements[b]) && after.Valid(after.elements[a]);
        }
        public Change? GetChange(int index,int orderedMember)
            => (Volatile.Read(ref changes) ?? CreateChanges())[orderedMember][index];
    }
}
