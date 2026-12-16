namespace Immutive.StructuralView.Engine;

// Optional typed access to repeated elements. The tree owns their identities,
// child nodes and evaluation slots, independently of the schema provider.
internal readonly record struct ElementMembers(PathSegment Segment, DeferredItems<StructureNode> Members);

internal interface ITypedElements
{
    // Only for elements where all members are scalar and share this tree's node slots.
    ElementMembers? GetScalarMembers(int index) => null;
    // Only complete scalar members of the same elements may share the typed slots.
    ITypedElements? SelectMembers(string[] ids) => null;
    // A null result for an individual element requests normal traversal (null, cycle or depth limit).
    Func<int,StructureNode?>? BindScalar(string member) => null;
    Func<int,bool?>? BindPredicate(string member, Func<object?,bool> test) => null;
    IElementComparison? BindComparison(ITypedElements other, StructurePath path, int count,
        Func<int, (int Before, int After)>? match = null);
}

// A typed single-side value cache owned by the inspection tree. The scalar
// node is a lazy view of the same slot, not a separate evaluation.
internal interface ITypedMember
{
    bool? TryEqual(int index, ITypedMember other, int otherIndex);
    object? Value(int index);
    StructureNode Node(int index);
}

// Typed access to the actual original source slot, not reconstructed values.
internal interface IElementSlots<T>
{
    T GetElement(int slot);
}

internal sealed class ElementSlots<T>(Func<int,T> read):IElementSlots<T>
{
    public T GetElement(int slot)=>read(slot);
}

internal interface IElementComparison
{
    int VisitPrefix(IChangeVisitor visitor) => 0;
    // A null result delegates just this element to the ordinary alignment.
    bool? TryVisit(int index, IChangeVisitor visitor) => null;
}

// A matched scalar is a leaf at the element's own path.
internal interface IScalarRangeComparison : IElementComparison
{
    int MatchedCount { get; }
    Change? GetChange(int index);
    IEnumerable<Change> EnumerateMatchedChanges();
}

// Only groups with direct scalar children have a member order and per-member changes.
internal interface IMemberComparison : IElementComparison
{
    bool SupportsElement(int index);
    int MemberCount { get; }
    int MemberIndex(int orderedMember);
    Change? GetChange(int index, int orderedMember);
}
