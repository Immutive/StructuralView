namespace Immutive.StructuralView.Engine;

// A scalar element has one value at its own path and no member alignment.
internal sealed class TypedScalarSequence<T> : ITypedElements, IVisitElements
{
    private readonly ScalarBinding<T> plan;
    private readonly IEqualityComparer<T> comparer;
    private readonly DeferredInspectionList<T>? values;
    private readonly T[]? trustedArray;
    private readonly bool bulkDefault;
    internal DeferredInspectionList<StructureNode> Nodes { get; }

    internal TypedScalarSequence(IReadOnlyList<T> source,ScalarBinding<T> plan,
        IEqualityComparer<T> collectionComparer,IInspectionEquality? policy)
    {
        this.plan=plan;
        comparer=plan.UsesNativeScalarEquality ? collectionComparer : plan.Comparer;
        // A real array has no user-defined indexer; inputs remain immutable.
        trustedArray=source as T[];
        if(trustedArray is null)values=new(source.Count,i=>source[i]);
        bulkDefault=plan.UsesNativeScalarEquality && ReferenceEquals(comparer,EqualityComparer<T>.Default)
            && trustedArray is not null && IsPureDefaultType();
        ScalarMetadata metadata = policy is null ? plan : new ScalarMetadata(policy, plan.Formatter, plan.StandardFormatter);
        Nodes=new(source.Count,i=>new StructureNode.Scalar(new PathSegment.Index(i),Read(i),metadata));
    }

    private readonly IKeySlots? identities;

    public bool Visit(StructureNode.Group group, StructurePath path, IValueVisitor visitor)
    {
        for (int i=0; i<Nodes.Count; i++)
            if (!visitor.Value(new VisitPath(path,i,identities),Read(i))) return false;
        return true;
    }

    private readonly Func<int,T>? cell;
    internal TypedScalarSequence(int length, Func<int,T> read, ScalarBinding<T> plan, IKeySlots keys)
    {
        this.plan=plan;
        comparer=plan.Comparer;
        cell=read;
        identities=keys;
        Nodes=new(length,i=>plan.CreateNode(read(i),keys.KeyAt(i)));
    }

    private T Read(int index)=>trustedArray is {} array?array[index]:cell is {} get?get(index):values![index];

    private static bool IsPureDefaultType()
        => typeof(T)==typeof(int)||typeof(T)==typeof(uint)||typeof(T)==typeof(long)||
           typeof(T)==typeof(ulong)||typeof(T)==typeof(short)||typeof(T)==typeof(ushort)||
           typeof(T)==typeof(byte)||typeof(T)==typeof(sbyte)||typeof(T)==typeof(char)||
           typeof(T)==typeof(bool)||typeof(T)==typeof(float)||typeof(T)==typeof(double);

    public IElementComparison? BindComparison(ITypedElements other,StructurePath path,int count,
        Func<int,(int Before,int After)>? match=null)
        => match is null && other is TypedScalarSequence<T> typed && ReferenceEquals(plan,typed.plan)
            ? new ScalarComparison(this,typed,path,count) : null;

    private sealed class ScalarComparison : IScalarRangeComparison
    {
        private readonly TypedScalarSequence<T> left,right;
        private readonly StructurePath prefix;
        // Matched scalar elements are a contiguous prefix. Skip equality blocks
        // once, leaving any added or removed tail to the structural traversal.
        public int VisitPrefix(IChangeVisitor visitor)
        {
            int start = 0;
            while (start < MatchedCount)
            {
                int end = start + Math.Min(BlockSize, MatchedCount - start);
                if (equalBlocks is null || !equalBlocks[start / BlockSize])
                {
                    for (int index = start; index < end; index++)
                    {
                        T a = left.Read(index), b = right.Read(index);
                        if (!ScalarBinding<T>.PolicyEquals(a, b, left.comparer) &&
                            !visitor.Modified(new VisitPath(prefix, index, right.identities), a, b))
                            return -1;
                    }
                }
                start = end;
            }
            return MatchedCount;
        }

        private const int BlockSize=256;
        private readonly DeferredInspectionList<Change?> changes;
        private readonly DeferredInspectionList<bool>? equalBlocks;
        public int MatchedCount=>changes.Count;
        internal ScalarComparison(TypedScalarSequence<T> before,TypedScalarSequence<T> after,
            StructurePath path,int count)
        {
            left=before; right=after; prefix=path;
            if(before.bulkDefault && after.bulkDefault)
                equalBlocks=new(count/BlockSize+(count%BlockSize==0?0:1),block=>
                {
                    int start=block*BlockSize;
                    int length=Math.Min(BlockSize,count-start);
                    // Default equality, not byte equality: NaN and signed zero.
                    return MemoryExtensions.SequenceEqual<T>(
                        before.trustedArray!.AsSpan(start,length),after.trustedArray!.AsSpan(start,length),
                        EqualityComparer<T>.Default);
                });
            changes=new(count,i=>
            {
                var same=ScalarBinding<T>.PolicyEquals(before.Read(i),after.Read(i),before.comparer);
                return same ? null : new Change.Modified(path.Append(after.Nodes[i].Segment),before.Nodes[i],after.Nodes[i]);
            });
        }
        public Change? GetChange(int index)
            => equalBlocks is not null && equalBlocks[index/BlockSize]?null:changes[index];

        public IEnumerable<Change> EnumerateMatchedChanges()
        {
            if(equalBlocks is null)
            {
                for(int i=0;i<changes.Count;i++)
                    if(changes[i] is {} change)yield return change;
                yield break;
            }
            for(int block=0;block<equalBlocks.Count;block++)
            {
                if(equalBlocks[block])continue;
                int start=block*BlockSize;
                int end=start+Math.Min(BlockSize,changes.Count-start);
                for(int i=start;i<end;i++)
                    if(changes[i] is {} change)yield return change;
            }
        }
    }
}
