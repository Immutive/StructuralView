using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;

namespace Immutive.StructuralView.Engine;

internal sealed record TypedRowMember<TSource>(PathSegment.Member Name, ScalarMetadata? Scalar = null,
    Func<IReadOnlyList<TSource>, IVisitColumn<TSource>>? CreateColumn = null,
    Delegate? Getter = null);

internal sealed record TypedRowPlan<TSource>(
    Func<TSource, TraversalState, PathSegment, int, StructureNode> InspectRow,
    TypedRowMember<TSource>[] Members, MemberLayout Layout)
{
    internal bool AllScalar { get; } = Members.All(member => member.Scalar is not null);
    internal StructureGeneratedRows<TSource>? Loop { get; init; }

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
        => (row, identity) => InspectRow(row, state, identity, keySlot);
}

internal sealed class TypedColumn<TSource,TValue> : IVisitColumn<TSource>
{
    private readonly ScalarBinding<TValue> plan;
    private IReadOnlyList<TValue>? values;
    private Func<int,TValue>? readValue;
    private readonly int count;
    internal Func<TSource,TValue> Getter { get; }
    private readonly PathSegment.Member field;
    // Use prevalidated key values where alignment already evaluated the getter.
    private bool validated;
    private TValue Read(TSource row, int index) => validated ? values![index] : Getter(row);

    public bool Visit(TSource row, int index, in VisitPath path, IValueVisitor visitor)
        => visitor.Value(path.Field(field), Read(row, index));

    public bool Compare(TSource x, int left, ITypedColumn rightColumn, TSource y, int right,
        in VisitPath path, IChangeVisitor visitor)
    {
        var a = Read(x, left);
        // The two columns come from the same bound member. Only a validated
        // key needs to read the other side's precomputed value.
        var b = validated ? ((TypedColumn<TSource,TValue>)rightColumn).values![right] : Getter(y);
        return ScalarBinding<TValue>.PolicyEquals(a, b, plan.Comparer) ||
            visitor.Modified(path.Field(field), a, b);
    }

    private DeferredInspectionList<StructureNode>? nodes;

    internal TypedColumn(Func<TSource,TValue> getter,ScalarBinding<TValue> plan,
        PathSegment.Member member,IReadOnlyList<TSource> rows)
    {
        this.plan=plan;
        field=member;
        Getter=getter;
        count=rows.Count;
        readValue=i=>getter(rows[i]);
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

    public bool? TryEqual(int index,ITypedColumn other,int otherIndex)
        => other is TypedColumn<TSource,TValue> typed && ReferenceEquals(plan,typed.plan)
            ? ScalarBinding<TValue>.PolicyEquals(Values[index],typed.Values[otherIndex],plan.Comparer) : null;
    public object? Value(int index)=>Values[index];
    public StructureNode Node(int index)=>(Volatile.Read(ref nodes) ?? CreateNodes())[index];

    // Only called during construction, before this column is published. The
    // validated index already stores the original value at every source slot.
    internal void UseValidatedKeys(IReadOnlyList<TValue> keys)
    {
        values = keys;
        readValue = null;
        validated = true;
    }
}

// Flat scalar positional rows can avoid materializing groups, alignment
// nodes and boxed scalar values when testing equality.
internal sealed class TypedRows<T> : ITypedRows,IElementSlots<T>,IVisitRows
{
    private readonly IReadOnlyList<T> rows;
    private readonly TypedRowPlan<T> plan;
    private readonly TraversalState ancestry;
    private TypedRowMember<T>[] Members => plan.Members;
    private IReadOnlyList<ScalarRow>? scalarRows;
    private readonly IVisitColumn<T>[] columns;
    private IKeySlots? keys;
    private readonly bool checkReferences;

    private TypedRows(IReadOnlyList<T> rows,TypedRowPlan<T> plan,TraversalState ancestry)
    {
        this.rows=rows;
        this.plan=plan;
        this.ancestry=ancestry;
        checkReferences=!typeof(T).IsValueType && (typeof(T).IsInterface || ancestry.HasAncestor<T>());
        columns=Members.Select(m=>m.CreateColumn!(rows)).ToArray();
    }

    // Validity checks, keys, columns and projections can revisit one position.
    // A user indexer must share both its value and any failure across those reads.
    private static IReadOnlyList<T> CaptureRows(IEnumerable<T> source)
    {
        if (source is not IReadOnlyList<T> list) return source.ToArray();
        if (list is T[] or DeferredInspectionList<T> || list.GetType() == typeof(List<T>)) return list;
        return Memoize(list);

        static DeferredInspectionList<T> Memoize(IReadOnlyList<T> items)
            => new(items.Count, i => items[i]);
    }

    internal static StructureNode.Group? TryCreate(TypedRowPlan<T>? plan,IReadOnlyCollection<T> values,
        TraversalState ancestry,PathSegment segment,Type declaredType)
    {
        if(plan is null || plan.Members.Length==0 || !plan.AllScalar) return null;
        var policies=BclCollectionPolicies.Instance;
        if(policies.SequenceKind(values)!=GroupKind.Sequence ||
            !ReferenceEquals(policies.SequencePolicy(values),EqualityComparer<T>.Default)) return null;
        var rows=CaptureRows(values);
        var storage=new TypedRows<T>(rows,plan,ancestry);
        return StructureNode.Group.DeferredSequence(segment,rows.Count,storage.Row,declaredType,typedRows:storage);
    }

    internal static StructureNode.Group? TryCreateKeyed<K>(TypedRowPlan<T>? plan,IEnumerable<T> values,
        TraversalState ancestry,PathSegment segment,Type declaredType,Func<T,K> key,
        IEqualityComparer<K> comparer,string? policyId,Func<object?,CultureInfo,string?>? standard,
        Func<object?,CultureInfo,string?>? formatter,IInspectionEquality? valuePolicy,
        MemberInfo? directMember=null,Func<T,K>? declaredGetter=null) where K:notnull
    {
        if(plan is null || plan.Members.Length==0) return null;
        int slot = plan.FindKey(directMember, declaredGetter);
        if (!plan.AllScalar)
        {
            // 子グループを持つ行は通常のツリーで評価する。行キーと同じ取得関数の
            // 単一値だけは、照合時に確定したキーを使う。
            if (slot < 0 || plan.Members[slot].Scalar is not ScalarBinding<K>) return null;
            return InspectionRuntime.InspectConfiguredKeyedSequence(BclCollectionPolicies.Instance,
                values, segment, declaredType, key, comparer, policyId,
                plan.BindKey(ancestry, slot),
                standard, formatter, valuePolicy, deferChildren: true);
        }
        BclCollectionPolicies.Instance.RequireDefaultSequencePolicy(values);
        var rows=CaptureRows(values);
        var storage=new TypedRows<T>(rows,plan,ancestry);
        var policy=InspectionIdentity.CreateTyped(comparer,policyId);
        var sharedKey = slot < 0 ? null : storage.columns[slot] as TypedColumn<T,K>;
        K ReadKey(int i)
        {
            var row=rows[i];
            if(row is null)throw new ArgumentException("A keyed sequence element cannot be null.");
            var value=sharedKey is null?key(row):sharedKey.Getter(row);
            ArgumentNullException.ThrowIfNull(value);
            return value;
        }
        var slots=new TypedKeySlots<K>(rows.Count,ReadKey,comparer,policy,formatter,standard);
        sharedKey?.UseValidatedKeys(slots.Values);
        storage.keys=slots;
        return StructureNode.Group.DeferredKeyed(segment,storage.keys,
            storage.Row,declaredType,valuePolicy,storage);
    }

    public T GetElement(int slot)=>rows is T[] array ? array[slot] : rows[slot];

    private PathSegment RowSegment(int index) => keys is null ? new PathSegment.Index(index) : keys.KeyAt(index);
    private bool Valid(T row) => row is not null &&
        (checkReferences ? ancestry.CanEnter(row, true) : ancestry.CanDescend);

    public Func<int,StructureNode?>? BindScalar(string member)
    {
        int slot=plan.Layout.Find(member);
        if(slot<0) return null;
        var column=columns[slot];
        return index=>Valid(rows[index]) ? column.Node(index) : null;
    }

    public Func<int,bool?>? BindPredicate(string member, Func<object?,bool> test)
    {
        int slot=plan.Layout.Find(member);
        if(slot<0) return null;
        var column=columns[slot];
        return index=>Valid(rows[index]) ? test(column.Value(index)) : null;
    }

    private ScalarRow CreateRow(int index)
        => new(RowSegment(index), MemberNodes.CreateRow(plan.Layout, columns, index));

    // Publish one owner for member evaluation before exposing the first row.
    // If a group was requested first, its children already own the slots and
    // scalar traversal must go through them. No additional cache in that case.
    private IReadOnlyList<ScalarRow> RowsForTraversal(bool scalarsOnly)
    {
        if (Volatile.Read(ref scalarRows) is { } existing) return existing;
        IReadOnlyList<ScalarRow> created = scalarsOnly
            ? new DeferredInspectionList<ScalarRow>(rows.Count, CreateRow)
            : Array.Empty<ScalarRow>();
        return Interlocked.CompareExchange(ref scalarRows, created, null) ?? created;
    }

    public ScalarRow? GetScalarRow(int index)
    {
        // A custom indexer can itself enter the tree. Keep its original evaluation boundary.
        if (rows is DeferredInspectionList<T>) return null;
        var cache = RowsForTraversal(scalarsOnly: true);
        return cache.Count != 0 && Valid(GetElement(index)) ? cache[index] : null;
    }

    private bool CanUseLoop => keys is null && !checkReferences && ancestry.CanDescend;

    public bool Visit(StructureNode.Group group, StructurePath path, IValueVisitor visitor)
    {
        int count = rows.Count;
        int start = plan.Loop is { } loop && CanUseLoop && rows is T[] array
            ? visitor.VisitArray(loop, array, path, plan.Layout) : 0;
        if (start < 0) return false;
        for (int index = start; index < count; index++)
        {
            var row = GetElement(index);
            if (!Valid(row))
            {
                var child = group.Children[index];
                if (!StructureVisits.Walk(child, path.Append(child.Segment), visitor)) return false;
                continue;
            }
            var location = new VisitPath(path, index, keys);
            if (!visitor.Enter(location, GroupKind.Object)) return false;
            foreach (var column in columns)
                if (!column.Visit(row, index, location, visitor)) return false;
            if (!visitor.Leave(location, GroupKind.Object)) return false;
        }
        return true;
    }

    private StructureNode Row(int index)
    {
        var value=rows[index];
        if (!Valid(value)) return plan.InspectRow(value, ancestry, RowSegment(index), -1);
        var cache = RowsForTraversal(scalarsOnly: false);
        var row = cache.Count == 0 ? CreateRow(index) : cache[index];
        return StructureNode.Group.ColumnRow(row, plan.Layout, typeof(T));
    }

    public ITypedRowComparison? BindComparison(ITypedRows other,StructurePath path,int count,
        Func<int,(int Before,int After)>? match=null)
        => other is TypedRows<T> typed && ReferenceEquals(Members,typed.Members)
            ? new RowComparison(this,typed,path,count,match) : null;

    public ITypedRows? SelectMembers(string[] ids)
    {
        var slots = Array.ConvertAll(ids, plan.Layout.Find);
        Array.Sort(slots);
        if (slots.Length == 0 || slots[0] < 0) return null;
        for (int i = 1; i < slots.Length; i++)
            if (slots[i] == slots[i - 1]) return null;
        return slots.Length == Members.Length ? this : new SelectedRows(this, slots);
    }

    private sealed class SelectedRows(TypedRows<T> source, int[] slots) : ITypedRows
    {
        private readonly TypedRows<T> rows = source;
        private readonly int[] columns = slots;

        public ITypedRowComparison? BindComparison(ITypedRows other, StructurePath path, int count,
            Func<int, (int Before, int After)>? match = null)
            => other is SelectedRows right && ReferenceEquals(rows.Members, right.rows.Members)
                && columns.AsSpan().SequenceEqual(right.columns)
                ? new RowComparison(rows, right.rows, path, count, match, columns) : null;
    }

    private sealed class RowComparison : ITypedRowComparison, IVisitChanges
    {
        private readonly TypedRows<T> before,after;
        private readonly int count;
        private readonly Func<int,(int Before,int After)>? match;
        private DeferredInspectionList<Change?>[]? changes;
        private readonly ImmutableArray<int> order;

        // Reuse only the last changed row. Concurrent readers may miss this hint
        // but never share paths between different rows or invoke key comparers.
        private StructurePath? lastRow;

        private StructurePath RowPath(StructurePath path, int index)
        {
            var previous = Volatile.Read(ref lastRow);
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
            Volatile.Write(ref lastRow, current);
            return current;
        }

        internal RowComparison(TypedRows<T> before,TypedRows<T> after,StructurePath path,int count,
            Func<int,(int Before,int After)>? match, int[]? selection = null)
        {
            this.before=before;
            this.after=after;
            this.count=count;
            this.match=match;
            prefix=path;
            selected=selection;
            // MemberIndex addresses the selected object in declaration order.
            // Column reads still address the original, shared value slots.
            order = selection is null ? before.plan.Layout.Order
                : new MemberLayout([.. selection.Select(i => before.Members[i].Name)]).Order;
        }

        private DeferredInspectionList<Change?>[] CreateChanges()
        {
            var candidate = order.Select(slot =>
            {
                int column = selected?[slot] ?? slot;
                var left = before.columns[column];
                var right = after.columns[column];
                return new DeferredInspectionList<Change?>(count, index =>
                {
                    var (b, a) = Pair(index);
                    var equal = left.TryEqual(b, right, a)
                        ?? throw new InvalidOperationException("Inconsistent bound scalar plans.");
                    return equal ? null : new Change.Modified(RowPath(prefix,a)
                        .Append(after.Members[column].Name), left.Node(b), right.Node(a));
                });
            }).ToArray();
            return Interlocked.CompareExchange(ref changes,candidate,null) ?? candidate;
        }

        private readonly StructurePath prefix;
        private readonly int[]? selected;

        public int VisitPrefix(IChangeVisitor visitor)
        {
            if (selected is not null || match is not null || before.plan.Loop is not { } loop ||
                !before.CanUseLoop || !after.CanUseLoop || !ReferenceEquals(after.plan.Loop, loop) ||
                before.rows is not T[] left || after.rows is not T[] right) return 0;
            return visitor.VisitArray(loop, left, right, count, prefix, after.plan.Layout);
        }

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
                int col = selected?[slot] ?? slot;
                if (!before.columns[col].Compare(left, b, after.columns[col],
                    right, a, location, visitor)) return false;
            }
            return true;
        }

        public int MemberCount=>order.Length;
        public int MemberIndex(int orderedMember)=>order[orderedMember];
        private (int Before,int After) Pair(int index)=>match?.Invoke(index) ?? (index,index);
        public bool SupportsRow(int index)
        {
            if(index>=count)return false;
            var (b,a)=Pair(index);
            return b>=0 && a>=0 && before.Valid(before.rows[b]) && after.Valid(after.rows[a]);
        }
        public Change? GetChange(int index,int orderedMember)
            => (Volatile.Read(ref changes) ?? CreateChanges())[orderedMember][index];
    }
}
