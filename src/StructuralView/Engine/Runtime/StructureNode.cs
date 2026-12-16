using System.Collections.Immutable;
using System.Globalization;

namespace Immutive.StructuralView.Engine;

/// <summary>元スナップショット内の比較用セグメントです。</summary>
internal abstract record PathSegment
{
    private PathSegment() { }

    internal abstract bool IsRoot { get; }

    /// <summary>検査ルート専用のセグメント。パスには含めません。</summary>
    [System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
    public sealed record Root : PathSegment
    {
        private string DebuggerText => "$";
        internal static Root Instance { get; } = new(StructurePath.Root);
        internal StructurePath Path { get; }
        internal object? Owner { get; }
        internal Root(StructurePath path, object? owner = null) => (Path, Owner) = (path, owner);
        // The root path marks the producing catalog by reference only. A path
        // never retains a catalog, its delegates or inputs. All roots are equal.
        /// <inheritdoc/>
        public bool Equals(Root? other) => other is not null;
        /// <inheritdoc/>
        public override int GetHashCode() => typeof(Root).GetHashCode();
        internal override bool IsRoot => true;
    }

    /// <summary>宣言メンバーの比較用IDによるセグメント。</summary>
    [System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
    public sealed record Member : PathSegment
    {
        private string DebuggerText => InspectionDebugView.Segment(this);
        /// <summary>比較に用いるメンバーID。表示名とは独立。</summary>
        public string Id { get; }
        internal string OriginalName { get; }
        internal Type? DeclaringType { get; }
        // その階層で表示規則を引くための入力型。宣言の同一性や経路の比較には使わない。
        internal Type? PresentationOwner { get; }
        // For a member transformed by WithKey, keep the original declaration.
        // Logical path equality remains based exclusively on Id.
        internal Member? KeySource { get; init; }
        internal Func<CultureInfo, string?>? Label { get; }
        // Immutable declaration metadata; deliberately excluded from identity.
        internal ProjectionOverride? ProjectionDefaults { get; }

        internal Member(string id, string? originalName = null, Type? declaringType = null,
            Func<CultureInfo, string?>? label = null, ProjectionOverride? projectionDefaults = null,
            Type? presentationOwner = null)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Member ID must be nonempty.", nameof(id));
            Id = id;
            OriginalName = originalName ?? id;
            DeclaringType = declaringType;
            PresentationOwner = presentationOwner ?? declaringType;
            Label = label;
            ProjectionDefaults = projectionDefaults;
        }

        internal override bool IsRoot => false;
        /// <inheritdoc/>
        public bool Equals(Member? other) => other is not null && StringComparer.Ordinal.Equals(Id, other.Id);
        /// <inheritdoc/>
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);
    }

    /// <summary>型付き比較ポリシーに従うキーセグメント。</summary>
    [System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
    public sealed record Key : PathSegment
    {
        private string DebuggerText => InspectionDebugView.Segment(this);
        /// <summary>元の値。</summary>
        public object? Value { get; }
        /// <summary>キーの宣言型。キーを持たないグループではnull。</summary>
        public Type KeyType => Policy.ValueType;
        internal ScalarMetadata Metadata { get; }
        internal IInspectionEquality Policy => Metadata.Policy;
        internal Func<object?, CultureInfo, string?>? Formatter => Metadata.Formatter;
        internal Func<object?, CultureInfo, string?>? StandardFormatter => Metadata.StandardFormatter;

        internal Key(object? value, ScalarMetadata metadata)
            => (Value, Metadata) = (value, metadata);

        internal Key(object? value, IInspectionEquality policy,
            Func<object?, CultureInfo, string?>? formatter = null,
            Func<object?, CultureInfo, string?>? standardFormatter = null)
            : this(value, new ScalarMetadata(policy, formatter, standardFormatter)) { }

        internal static Key Create<T>(T value, IEqualityComparer<T>? comparer = null, string? policyId = null)
            where T : notnull
        {
            ArgumentNullException.ThrowIfNull(value);
            return new(value, ScalarMetadata.Create(comparer, policyId));
        }

        internal static Key CreateSetElement<T>(T value, IEqualityComparer<T>? comparer = null, string? policyId = null)
            => new(value, ScalarMetadata.Create(comparer, policyId));

        internal override bool IsRoot => false;
        /// <inheritdoc/>
        public bool Equals(Key? other) => other is not null &&
            InspectionIdentity.SamePolicy(Policy, other.Policy) &&
            InspectionIdentity.KeyEqual(Policy, Value, other.Value);
        /// <inheritdoc/>
        public override int GetHashCode() => InspectionIdentity.Hash(Policy, Value);
    }

    /// <summary>位置照合するコレクションのセグメント。</summary>
    [System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
    public sealed record Index : PathSegment
    {
        private string DebuggerText => InspectionDebugView.Segment(this);
        /// <summary>0から始まる元の位置。</summary>
        public int Position { get; }
        internal Index(int position)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(position);
            Position = position;
        }
        internal override bool IsRoot => false;
    }
}

/// <summary>検査で取得した不変な元スナップショットのノード。</summary>
internal abstract record StructureNode
{
    /// <summary>元ツリーでの比較用セグメント。</summary>
    public PathSegment Segment { get; private init; }

    // Reuse the payload for a matched key with a different actual spelling.
    // Logical identity is unchanged; no subtree copy or revalidation is needed.
    internal StructureNode WithEquivalentSegment(PathSegment segment)
        => Segment.Equals(segment) ? this with { Segment = segment }
            : throw new ArgumentException("The replacement must have the same logical identity.", nameof(segment));

    // Mount an independent logical root beneath a catalog namespace. Only
    // its own segment changes; descendants, value policy and lazy slots remain shared.
    internal StructureNode MountCatalogRoot(PathSegment.Member member)
    {
        ArgumentNullException.ThrowIfNull(member);
        if(!Segment.IsRoot)throw new ArgumentException("Only a root can be mounted.");
        return this with {Segment=member};
    }

    // A placed field keeps the original payload, lazy child slots and key policy.
    internal StructureNode MountMember(PathSegment.Member member)
    {
        if (Segment is not PathSegment.Member original)
            throw new ArgumentException("Only a member can be placed directly.");
        return this with { Segment = new PathSegment.Member(member.Id, original.OriginalName,
            original.DeclaringType, original.Label, original.ProjectionDefaults, original.PresentationOwner) };
    }

    private StructureNode(PathSegment segment)
        => Segment = segment ?? throw new ArgumentNullException(nameof(segment));

    // Content comparison ignores only this node's own segment, not descendant
    // identities. The full record equality includes the segment.
    internal abstract bool ContentEquals(StructureNode other);

    /// <summary>展開しない型付きの値。nullも存在する値として保持します。</summary>
    [System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
    public sealed record Scalar : StructureNode
    {
        private string DebuggerText => InspectionDebugView.Node(this);
        /// <summary>元の値。</summary>
        public object? Value { get; }
        /// <summary>値の宣言型。</summary>
        public Type DeclaredType => Policy.ValueType;
        internal ScalarMetadata Metadata { get; }
        internal IInspectionEquality Policy => Metadata.Policy;
        internal Func<object?, CultureInfo, string?>? Formatter => Metadata.Formatter;
        internal Func<object?, CultureInfo, string?>? StandardFormatter => Metadata.StandardFormatter;

        internal Scalar(PathSegment segment, object? value, IInspectionEquality policy,
            Func<object?, CultureInfo, string?>? formatter = null,
            Func<object?, CultureInfo, string?>? standardFormatter = null)
            : this(segment, value, new ScalarMetadata(policy, formatter, standardFormatter)) { }

        internal Scalar(PathSegment segment, object? value, ScalarMetadata metadata) : base(segment)
            => (Value, Metadata) = (value, metadata);

        internal bool IsMapKey { get; private init; }

        internal static Scalar FromMapKey(PathSegment.Key key)
            => new(key, key.Value, key.Metadata) { IsMapKey = true };

        internal static Scalar Create<T>(PathSegment segment, T value,
            IEqualityComparer<T>? comparer = null, string? policyId = null)
            => new(segment, value, ScalarMetadata.Create(comparer, policyId));

        internal override bool ContentEquals(StructureNode other)
            => other is Scalar scalar && IsMapKey == scalar.IsMapKey && InspectionIdentity.SamePolicy(Policy, scalar.Policy) &&
                InspectionIdentity.Equal(Policy, Value, scalar.Value);

        /// <inheritdoc/>
        public bool Equals(Scalar? other) => ReferenceEquals(this, other) ||
            other is not null && base.Equals(other) && ContentEquals(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), IsMapKey, InspectionIdentity.Hash(Policy, Value));
    }

    /// <summary>比較意味論と子ノードを保持する構造ノード。</summary>
    [System.Diagnostics.DebuggerDisplay("{DebuggerText,nq}")]
    public sealed record Group : StructureNode
    {
        private string DebuggerText => InspectionDebugView.Node(this);
        /// <summary>比較に用いるグループ種別。</summary>
        public GroupKind Kind { get; }
        /// <summary>キーの宣言型。キーを持たないグループではnull。</summary>
        public Type? KeyType => metadata?.Key?.ValueType;
        /// <summary>元ツリーの読み取り専用子ノード列。</summary>
        public ResultArray<StructureNode> Children { get; }
        internal Type? DeclaredType { get; }
        private readonly GroupMetadata? metadata;
        private HashSet<StructureNode>? unordered;
        private KeyedIndex<PathSegment.Key>? keyIndex;
        private readonly IKeySlots? typedKeys;
        internal MemberLayout? Layout { get; }
        private readonly ImmutableArray<PathSegment.Key> deferredKeys;
        private readonly ImmutableArray<int> selectedPositions;
        internal bool HasSelectedPositions=>!selectedPositions.IsDefault;
        internal int OriginalPosition(int slot)=>selectedPositions.IsDefault?slot:selectedPositions[slot];
        internal int FindChild(PathSegment segment) => (Kind, segment) switch
        {
            (GroupKind.Sequence, PathSegment.Index index) => FindPosition(index.Position),
            (GroupKind.KeyedSequence or GroupKind.Map or GroupKind.Set, PathSegment.Key key)
                when TryFindKey(key, out int slot) => slot,
            (GroupKind.Object, PathSegment.Member member) => FindMember(member.Id),
            _ => -1
        };

        internal int FindPosition(int position)
        {
            if(selectedPositions.IsDefault)return position>=0&&position<Children.Count?position:-1;
            int low=0,high=selectedPositions.Length-1;
            while(low<=high)
            {
                int mid=low+(high-low)/2;
                int current=selectedPositions[mid];
                if(current==position)return mid;
                if(current<position)low=mid+1;else high=mid-1;
            }
            return -1;
        }

        internal Group(PathSegment segment, GroupKind kind, ImmutableArray<StructureNode> children,
            IInspectionEquality? keyPolicy = null, IInspectionEquality? valuePolicy = null,
            object? orderingPolicy = null, Type? declaredType = null) : base(segment)
        {
            if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if (children.IsDefault) throw new ArgumentException("Children must be initialized.", nameof(children));
            bool keyed = kind is GroupKind.Map or GroupKind.Set or GroupKind.KeyedSequence;
            // Priority queues are positional sequences, but retain priority
            // equality and ordering policies even when they are empty.
            bool prioritySequence = kind == GroupKind.Sequence && orderingPolicy is not null;
            if ((keyed || prioritySequence) != (keyPolicy is not null))
                throw new ArgumentException("Keyed groups and priority sequences require their declared key/priority policy.", nameof(keyPolicy));

            // Contiguous Sequence indices need no duplicate set. Small groups
            // avoid the allocation too; the final producer integration may
            // provide a validated construction path.
            HashSet<PathSegment>? seen = kind != GroupKind.Sequence && children.Length > 8
                ? new(children.Length) : null;
            for (int i = 0; i < children.Length; i++)
            {
                var child = children[i] ?? throw new ArgumentException("Child cannot be null.", nameof(children));
                bool valid = kind switch
                {
                    GroupKind.Object => child.Segment is PathSegment.Member,
                    GroupKind.Sequence => child.Segment is PathSegment.Index index && index.Position == i,
                    GroupKind.Map or GroupKind.KeyedSequence => child.Segment is PathSegment.Key { Value: not null },
                    GroupKind.Set => child.Segment is PathSegment.Key,
                    _ => false
                };
                if (!valid) throw new ArgumentException("Child identity is incompatible with the group kind.", nameof(children));
                if (keyed && !InspectionIdentity.SamePolicy(keyPolicy, ((PathSegment.Key)child.Segment).Policy))
                    throw new ArgumentException("Child identity policy differs from group policy.", nameof(children));
                if (kind == GroupKind.Sequence) continue;
                if (seen is not null)
                {
                    if (!seen.Add(child.Segment))
                        throw new ArgumentException("Duplicate child identity.", nameof(children));
                }
                else
                {
                    for (int j = 0; j < i; j++)
                        if (children[j].Segment.Equals(child.Segment))
                            throw new ArgumentException("Duplicate child identity.", nameof(children));
                }
            }

            Kind = kind;
            Children = new(children);
            DeclaredType = declaredType;
            metadata = keyPolicy is null && valuePolicy is null && orderingPolicy is null
                ? null : new(keyPolicy, valuePolicy, orderingPolicy);
        }

        // Known positional identity and count. Validate each slot
        // on demand rather than evaluating the entire sequence in the ctor.
        internal ITypedElements? TypedElements { get; }
        private readonly object? sourceSlots;
        // A selection can reuse member comparisons while exposing different nodes.
        internal ITypedElements? OriginalElements => sourceSlots is null ? TypedElements : null;
        internal IElementSlots<T>? GetElementSlots<T>()=> (sourceSlots??TypedElements) as IElementSlots<T>;

        // Both the tree and comparison share the same value, failure and node,
        // whether the segment is an index or a coordinate key.
        internal static Group DeferredScalars<T>(PathSegment segment, TypedScalarSequence<T> sequence,
            Type declaredType, IInspectionEquality? policy, IKeySlots? keys = null, object? slots = null)
            => new(segment,sequence.Nodes,declaredType,policy,sequence,keys,slots);

        private Group(PathSegment segment, DeferredInspectionList<StructureNode> nodes,
            Type declaredType, IInspectionEquality? policy, ITypedElements sequence, IKeySlots? keys, object? slots) : base(segment)
        {
            sourceSlots=slots;
            typedKeys=keys;
            Kind=keys is null ? GroupKind.Sequence : GroupKind.Map;
            DeclaredType=declaredType;
            metadata=policy is null && keys is null?null:new(keys?.Policy,policy,null);
            TypedElements=sequence;
            Children=new(nodes);
        }

        internal static Group DeferredSequence(PathSegment segment, int count,
            Func<int,StructureNode> getChild, Type declaredType,IInspectionEquality? valuePolicy=null,
            ITypedElements? typedElements=null,object? elementSlots=null)
            => new Group(segment,count,getChild,declaredType,valuePolicy,typedElements,elementSlots:elementSlots);

        private Group(PathSegment segment, int count, Func<int,StructureNode> getChild,
            Type declaredType,IInspectionEquality? valuePolicy,ITypedElements? typedElements,ImmutableArray<int> positions=default,object? elementSlots=null) : base(segment)
        {
            selectedPositions=positions;
            sourceSlots=elementSlots;
            TypedElements=typedElements;
            Kind = GroupKind.Sequence;
            DeclaredType = declaredType;
            metadata=valuePolicy is null?null:new(null,valuePolicy,null);
            Children = new(new DeferredInspectionList<StructureNode>(count, i =>
            {
                var child = getChild(i);
                if (child is null || child.Segment is not PathSegment.Index index || index.Position != OriginalPosition(i))
                    throw new ArgumentException("Invalid deferred sequence identity.");
                return child;
            }));
        }

        // Known declaration identity: construct children on access.
        internal static Group DeferredObject(PathSegment segment,
            ImmutableArray<PathSegment.Member> members,Func<int,StructureNode> getChild,Type declaredType)
            => new(segment,new MemberLayout(members),getChild,declaredType);

        internal static Group DeferredObject(PathSegment segment,
            MemberLayout layout,Func<int,StructureNode> getChild,Type declaredType)
            => new(segment,layout,getChild,declaredType);

        internal static Group DeferredObject(ElementMembers element, MemberLayout layout, Type declaredType)
            => new(element.Segment, layout, element.Members, declaredType);

        private Group(PathSegment segment, MemberLayout layout,
            Func<int, StructureNode> getChild, Type declaredType)
            : this(segment, layout, MemberNodes.Create(layout,getChild), declaredType) { }

        private Group(PathSegment segment, MemberLayout layout,
            DeferredItems<StructureNode> children, Type declaredType) : base(segment)
        {
            Kind=GroupKind.Object;
            DeclaredType=declaredType;
            Layout=layout;
            Children=new(children);
        }

        internal static Group DeferredKeyed(PathSegment segment,GroupKind kind,
            ImmutableArray<PathSegment.Key> keys,IInspectionEquality policy,
            Func<int,StructureNode> getChild,Type declaredType,IInspectionEquality? valuePolicy,ITypedElements? typedElements=null,
            object? elementSlots=null)
            => new Group(segment,kind,keys,policy,getChild,declaredType,valuePolicy,typedElements,elementSlots:elementSlots);

        internal PathSegment.Member MemberIdentity(int index)
            => Layout is { } layout ? layout.Members[index] : (PathSegment.Member)Children[index].Segment;

        internal ImmutableArray<PathSegment.Member> MemberIdentities()
            => Layout?.Members ?? Enumerable.Range(0, Children.Count).Select(MemberIdentity).ToImmutableArray();

        internal int FindMember(string id)
        {
            if (Layout is { } layout) return layout.Find(id);
            for (int i = 0; i < Children.Count; i++)
                if (MemberIdentity(i).Id == id) return i;
            return -1;
        }

        internal PathSegment.Key KeyIdentity(int index)
            => typedKeys is {} typed?typed.KeyAt(index):
                deferredKeys.IsDefault?(PathSegment.Key)Children[index].Segment:deferredKeys[index];

        internal static Group DeferredKeyed(PathSegment segment,IKeySlots keys,
            Func<int,StructureNode> getChild,Type declaredType,IInspectionEquality? valuePolicy,
            ITypedElements? typedElements,object? elementSlots=null)
            =>new(segment,keys,getChild,declaredType,valuePolicy,typedElements,GroupKind.KeyedSequence,elementSlots);

        internal static Group DeferredCells(PathSegment segment,IKeySlots keys,
            Func<int,StructureNode> getChild,Type declaredType,object slots)
            => new(segment,keys,getChild,declaredType,null,null,GroupKind.Map,slots);

        private Group(PathSegment segment,IKeySlots keys,Func<int,StructureNode> getChild,
            Type declaredType,IInspectionEquality? valuePolicy,ITypedElements? typedElements,GroupKind kind,object? slots):base(segment)
        {
            sourceSlots=slots;
            typedKeys=keys;
            TypedElements=typedElements;
            Kind=kind;
            DeclaredType=declaredType;
            metadata=new(keys.Policy,valuePolicy,null);
            Children=new(new DeferredInspectionList<StructureNode>(keys.Count,i=>
            {
                var child=getChild(i);
                if(!ReferenceEquals(keys.KeyAt(i),child.Segment) && !keys.KeyAt(i).Equals(child.Segment))
                    throw new ArgumentException("Invalid deferred key identity.");
                return child;
            }));
        }

        internal KeySlotAlignment AlignKeys(Group after)
            => typedKeys is {} before && after.typedKeys is {} current && before.TryAlign(current) is {} aligned
                ?aligned:KeyIndex().AlignSlots(after.KeyIndex());

        internal int FindPeerSlot(int slot, Group peer)
        {
            if (Kind == GroupKind.Sequence) return peer.FindPosition(OriginalPosition(slot));
            if (typedKeys is { } keys && peer.typedKeys is { } other) return keys.FindIn(slot, other);
            return peer.TryFindKey(KeyIdentity(slot), out int position) ? position : -1;
        }

        internal bool TryFindKey(PathSegment.Key key,out int index)
        {
            if(typedKeys is {} typed)
            {
                if(InspectionIdentity.SamePolicy(typed.Policy,key.Policy))return typed.TryFind(key.Value,out index);
                index=-1;
                return false;
            }
            return KeyIndex().TryGetValue(key,out index);
        }

        // The source already owns the cached value and failure. A projection
        // of one terminal member only needs to translate the slot.
        internal Group SelectMember(int slot, MemberLayout layout)
            => new(Segment, layout, new SingleMember(this, slot), DeclaredType!);

        private sealed class SingleMember(Group group, int slot) : DeferredItems<StructureNode>(1)
        {
            private StructureNode source = group;
            public override StructureNode this[int index]
            {
                get
                {
                    if (index != 0) throw new IndexOutOfRangeException();
                    var current = Volatile.Read(ref source);
                    if (current is not Group parent) return current;
                    var member = parent.Children[slot];
                    if (member is Scalar) Volatile.Write(ref source, member);
                    return member;
                }
            }
        }

        internal Group SelectMembers(int[] slots,Func<int,StructureNode> select)
        {
            if(Kind!=GroupKind.Object)throw new InvalidOperationException("Expected object.");
            ValidateSlots(slots);
            // Ascending, distinct slots covering every member are the identity
            // mapping. The selector still defines a fresh lazy child per slot.
            if (slots.Length == Children.Count && Layout is { } layout)
                return DeferredObject(Segment, layout, select, DeclaredType!);
            var members = ImmutableArray.CreateBuilder<PathSegment.Member>(slots.Length);
            foreach (int slot in slots) members.Add(MemberIdentity(slot));
            return DeferredObject(Segment,members.MoveToImmutable(),
                i=>select(slots[i]),DeclaredType!);
        }

        private void ValidateSlots(int[] slots)
        {
            int previous=-1;
            foreach(int slot in slots)
            {
                if(slot<=previous||slot>=Children.Count)throw new ArgumentException("Selection slots must be unique and ascending.");
                previous=slot;
            }
        }

        // Appending a view preserves all original scalar members. Re-enable
        // the shortcut only when a selection consists entirely of those members.
        internal Group AppendElementView(Func<int, StructureNode> select)
            => new(this, select, metadata?.Value, TypedElements is null or OriginalMembers
                ? TypedElements : new OriginalMembers(TypedElements));

        private sealed class OriginalMembers(ITypedElements source) : ITypedElements
        {
            public ITypedElements? SelectMembers(string[] ids) => source.SelectMembers(ids);

            public IElementComparison? BindComparison(ITypedElements other, StructurePath path,
                int count, Func<int, (int Before, int After)>? match = null) => null;
        }

        // General replacements, including comparer overrides, must use the
        // actual transformed nodes while retaining the key/index metadata.
        internal Group MapElementViews(Func<int,StructureNode> select, IInspectionEquality? valueOverride = null)
            => new(this, select, valueOverride is { Kind: EqualityPolicyKind.Default } ? null : valueOverride ?? metadata?.Value);

        private Group(Group original,Func<int,StructureNode> select, IInspectionEquality? valuePolicy,
            ITypedElements? selectedElements = null):base(original.Segment)
        {
            if(original.Kind is not (GroupKind.Sequence or GroupKind.KeyedSequence or GroupKind.Map or GroupKind.Set))
                throw new NotSupportedException("Expected repeated group.");
            if(original.metadata?.Ordering is not null)
                throw new NotSupportedException("Priority sequence.");
            Kind=original.Kind;
            DeclaredType=original.DeclaredType;
            metadata = ReferenceEquals(valuePolicy, original.metadata?.Value) ? original.metadata :
                new(original.metadata?.Key, valuePolicy, original.metadata?.Ordering);
            typedKeys=original.typedKeys;
            deferredKeys=original.deferredKeys;
            keyIndex=typedKeys is null&&Kind!=GroupKind.Sequence?original.KeyIndex():null;
            sourceSlots=original.sourceSlots??original.TypedElements;
            TypedElements=selectedElements;
            selectedPositions=original.selectedPositions;
            Children=new(new DeferredInspectionList<StructureNode>(original.Children.Count,i=>
            {
                var child=select(i);
                var expected=Kind==GroupKind.Sequence?(PathSegment)new PathSegment.Index(OriginalPosition(i)):
                    original.KeyIdentity(i);
                if(!expected.Equals(child.Segment))throw new ArgumentException("Changed element identity.");
                return child;
            }));
        }

        internal Group SelectElements(int[]? slots,Func<int,StructureNode> select, bool keysOnly = false,
            ITypedElements? selectedElements = null)
        {
            // For key-only views the dictionary's value comparer is irrelevant.
            // Keep the default policy for its declared type so that switching
            // from keys to values can still align the individual entries.
            var valuePolicy = keysOnly ? null : metadata?.Value;
            if (slots is null) return new Group(this, select, valuePolicy, selectedElements);
            ValidateSlots(slots);
            if(Kind==GroupKind.Sequence)
            {
                if(metadata?.Key is not null)throw new NotSupportedException("Priority sequence selection is not supported.");
                var positions=slots.Select(OriginalPosition).ToImmutableArray();
                return new Group(Segment,slots.Length,i=>select(slots[i]),DeclaredType!,metadata?.Value,null,positions);
            }
            if(Kind is not (GroupKind.KeyedSequence or GroupKind.Map or GroupKind.Set))
                throw new InvalidOperationException("Expected keyed group.");
            var keys=slots.Select(KeyIdentity).ToImmutableArray();
            var original=Kind==GroupKind.KeyedSequence
                ?slots.Select(OriginalPosition).ToImmutableArray():default;
            return new Group(Segment,Kind,keys,metadata!.Key!,i=>select(slots[i]),DeclaredType!,valuePolicy,null,original);
        }

        internal int FindKey(object? key)
        {
            if(metadata?.Key is not {} policy)throw new InvalidOperationException("No key policy.");
            return (typedKeys is {} typed?typed.TryFind(key,out int index):KeyIndex().TryGetValue(new PathSegment.Key(key,policy),out index))?index:-1;
        }

        internal KeyedIndex<PathSegment.Key> KeyIndex()
        {
            var current = Volatile.Read(ref keyIndex);
            if (current is not null) return current;
            var created = KeyedIndex<PathSegment.Key>.Create(Children.Count,
                KeyIdentity, EqualityComparer<PathSegment.Key>.Default);
            return Interlocked.CompareExchange(ref keyIndex, created, null) ?? created;
        }

        private Group(PathSegment segment,GroupKind kind,ImmutableArray<PathSegment.Key> keys,
            IInspectionEquality policy,Func<int,StructureNode> getChild,Type declaredType,
            IInspectionEquality? valuePolicy,ITypedElements? typedElements,ImmutableArray<int> positions=default,object? elementSlots=null) : base(segment)
        {
            selectedPositions=positions;
            sourceSlots=elementSlots;
            TypedElements=typedElements;
            if(kind is not (GroupKind.KeyedSequence or GroupKind.Map or GroupKind.Set) || keys.IsDefault)
                throw new ArgumentException("Invalid keyed group.");
            foreach(var key in keys)
                if((kind!=GroupKind.Set && key.Value is null) ||
                    !InspectionIdentity.SamePolicy(policy,key.Policy))
                    throw new ArgumentException("Invalid key.");
            // The index enforces uniqueness and is reused by lookup and comparison.
            keyIndex = new(keys, EqualityComparer<PathSegment.Key>.Default);
            Kind=kind;
            DeclaredType=declaredType;
            deferredKeys=keys;
            metadata=new(policy,valuePolicy,null);
            Children=new(new DeferredInspectionList<StructureNode>(keys.Length,i=>
            {
                var child=getChild(i);
                if(!keys[i].Equals(child.Segment))
                    throw new ArgumentException("Invalid deferred key identity.");
                return child;
            }));
        }

        internal CollectionPolicyChange GetPolicyChanges(Group other)
        {
            var result = Kind == other.Kind ? CollectionPolicyChange.None : CollectionPolicyChange.Domain;
            if (!InspectionIdentity.SamePolicy(metadata?.Key, other.metadata?.Key))
                result |= CollectionPolicyChange.KeyEquality;
            if (!InspectionIdentity.SamePolicy(metadata?.Value, other.metadata?.Value))
                result |= CollectionPolicyChange.ValueEquality;
            if (!ReferenceEquals(metadata?.Ordering, other.metadata?.Ordering))
                result |= CollectionPolicyChange.Ordering;
            return result;
        }

        private bool IsUnordered => Kind is GroupKind.Object or GroupKind.Map or GroupKind.Set;

        private HashSet<StructureNode> Unordered()
        {
            var current = Volatile.Read(ref unordered);
            if (current is not null) return current;
            var created = new HashSet<StructureNode>(Children);
            return Interlocked.CompareExchange(ref unordered, created, null) ?? created;
        }

        internal override bool ContentEquals(StructureNode other)
            => other is Group group && GetPolicyChanges(group) == CollectionPolicyChange.None &&
                (IsUnordered ? Unordered().SetEquals(group.Unordered()) : Children.Equals(group.Children));

        /// <inheritdoc/>
        public bool Equals(Group? other) => ReferenceEquals(this, other) ||
            other is not null && base.Equals(other) && ContentEquals(other);

        private int ChildrenHash()
        {
            if (IsUnordered)
            {
                int sum = 0, xor = 0;
                foreach (var child in Children)
                {
                    int hash = child.GetHashCode();
                    sum = unchecked(sum + hash);
                    xor ^= hash;
                }
                return HashCode.Combine(Children.Length, sum, xor);
            }
            var ordered = new HashCode();
            ordered.Add(Children.Length);
            foreach (var child in Children) ordered.Add(child);
            return ordered.ToHashCode();
        }

        /// <inheritdoc/>
        public override int GetHashCode()
            => HashCode.Combine(base.GetHashCode(), Kind, ChildrenHash(),
                InspectionIdentity.PolicyHash(metadata?.Key),
                InspectionIdentity.PolicyHash(metadata?.Value),
                metadata?.Ordering is { } ordering ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(ordering) : 0);
    }
}
