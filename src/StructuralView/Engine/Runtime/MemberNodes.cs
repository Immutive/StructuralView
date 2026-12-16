using System.Runtime.ExceptionServices;

namespace Immutive.StructuralView.Engine;

// Object members already have a shared layout. Each element shares the member
// slots used by Read and Compare, avoiding per-element closures and page tables.
internal sealed class MemberNodes : DeferredItems<StructureNode>
{
    private readonly MemberLayout layout;
    private readonly int elementIndex;
    private ITypedMember[]? members;
    private Func<int, StructureNode>? read;
    // A selection often reads just one member of every element. Keep its
    // state inline until a different member is actually requested.
    private object? storage;
    private int firstIndex;
    private int remaining;
    private static readonly object Evaluating = new();

    private MemberNodes(MemberLayout layout, int elementIndex = 0) : base(layout.Members.Length)
    {
        this.layout = layout;
        remaining = layout.Members.Length;
        this.elementIndex = elementIndex;
    }

    internal static DeferredItems<StructureNode> Create(MemberLayout layout, ITypedMember[] members, int elementIndex)
        => members.Length <= 64 ? new MemberNodes(layout,elementIndex) { members = members.Length == 0 ? null : members }
            : WideElement(layout,members,elementIndex);

    private static DeferredInspectionList<StructureNode> WideElement(MemberLayout layout, ITypedMember[] members, int elementIndex)
        => Wide(layout, i => members[i].Node(elementIndex));

    internal static DeferredItems<StructureNode> Create(MemberLayout layout, Func<int, StructureNode> read)
    {
        int count = layout.Members.Length;
        if (count <= 64) return new MemberNodes(layout) { read = count == 0 ? null : read };
        return Wide(layout,read);
    }

    private static DeferredInspectionList<StructureNode> Wide(MemberLayout layout, Func<int,StructureNode> read)
        => new(layout.Members.Length, i => Validate(layout,i,read(i)));

    private static StructureNode Validate(MemberLayout layout, int index, StructureNode node)
        => layout.Members[index].Equals(node.Segment)
            ? node : throw new ArgumentException("Invalid deferred member identity.");

    public override StructureNode this[int index]
    {
        get
        {
            var current = Volatile.Read(ref storage);
            if (current is StructureNode first && firstIndex == index) return first;
            if (current is object?[] items && Volatile.Read(ref items[index]) is StructureNode node) return node;
            return Resolve(index);
        }
    }

    // Called under the list lock. A nested read of another member may
    // move an in-progress slot into an array while its getter is running.
    private ref object? Slot(int index)
    {
        if (storage is object?[] items) return ref items[index];
        if (storage is null) firstIndex = index;
        if (index == firstIndex) return ref storage;
        var expanded = new object?[Count];
        expanded[firstIndex] = storage;
        Volatile.Write(ref storage, expanded);
        return ref expanded[index];
    }

    private StructureNode Resolve(int index)
    {
        // As for a single page, nested reads may enter a different slot.
        // The list is private storage behind ResultArray, never exposed to callers.
        lock (this)
        {
            if ((uint)index >= (uint)Count) throw new IndexOutOfRangeException();
            ref object? slot = ref Slot(index);
            if (slot is StructureNode node) return node;
            if (slot is ExceptionDispatchInfo error) error.Throw();
            if (slot is not null) throw new InvalidOperationException("Reentrant deferred slot evaluation.");
            slot = Evaluating;
            try
            {
                var child = members is null ? read!(index) : members[index].Node(elementIndex);
                var result = Validate(layout,index,child);
                Volatile.Write(ref Slot(index),result);
                return result;
            }
            catch (Exception ex)
            {
                Slot(index) = ExceptionDispatchInfo.Capture(ex);
                throw;
            }
            finally
            {
                // A completed element must not keep the entire source alive.
                if (--remaining == 0)
                {
                    members = null;
                    read = null;
                }
            }
        }
    }
}
