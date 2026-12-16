using System.Collections.Immutable;

namespace Immutive.StructuralView.Engine;

internal static partial class StructureNodeExtensions
{
    /// <summary>取得済みの左右の検査結果を比較します。</summary>
    /// <remarks>元のノードを再利用し、未評価の値と差分は必要時に評価します。</remarks>
    public static Comparison CompareStructure(this StructureNode before, StructureNode after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (!before.Segment.IsRoot || !after.Segment.IsRoot)
            throw new ArgumentException("Comparison requires root nodes.");
        return new(() => before, () => after, ReferenceEquals(before, after));
    }

    private static IEnumerable<(int Before, int After)> MatchPositions(
        StructureNode.Group before, StructureNode.Group after)
    {
        int b = 0, a = 0;
        int left = before.Children.Count, right = after.Children.Count;
        // Each match consumes at least one slot. Bound even a non-yielding
        // iteration before materializing the result for deferred expansion.
        for (long remaining = (long)left + right; remaining > 0; remaining--)
        {
            if (b == left && a == right) yield break;
            if (a == right || b < left && before.OriginalPosition(b) < after.OriginalPosition(a))
                yield return (b++, -1);
            else if (b == left || after.OriginalPosition(a) < before.OriginalPosition(b))
                yield return (-1, a++);
            else yield return (b++, a++);
        }
        if (b != left || a != right)
            throw new InvalidOperationException("Position matching did not consume all elements.");
    }

    private static bool RectangularShapeChanged(StructureNode.Group before, StructureNode.Group after)
    {
        // A selected view may contain Cells alone. Comparing a shape in that
        // case would change the meaning of a single-coordinate selection.
        if (before.Kind != GroupKind.Object || before.DeclaredType is not { IsArray: true, IsSZArray: false }
            || after.DeclaredType is not { IsArray: true, IsSZArray: false }) return false;
        int left = before.FindMember("Shape"), right = after.FindMember("Shape");
        return left >= 0 && right >= 0 && !before.Children[left].Equals(after.Children[right]);
    }

    private static readonly AlignmentNode.Expansion Unchanged = new(false, null, []);

    internal static AlignmentNode.Expansion Expand(AlignmentNode parent)
    {
        var before = parent.Before;
        var after = parent.After;
        var path = parent.AfterPath ?? parent.BeforePath!;
        if (before is null)
            return new(false, new Change.Added(path, after!, parent.AfterIndex), []);
        if (after is null)
            return new(false, new Change.Removed(path, before, parent.BeforeIndex), []);
        if (before is not StructureNode.Group b || after is not StructureNode.Group a ||
            b.GetPolicyChanges(a) != CollectionPolicyChange.None)
        {
            if (ReferenceEquals(before, after) || before.ContentEquals(after)) return Unchanged;
            return new(before is StructureNode.Group || after is StructureNode.Group,
                new Change.Modified(path, before, after), []);
        }

        return ExpandGroups(parent, b, a, path);
    }

    // Keep the captures for deferred children out of the scalar path.
    private static AlignmentNode.Expansion ExpandGroups(AlignmentNode parent,
        StructureNode.Group b, StructureNode.Group a, StructurePath path)
    {

        if (RectangularShapeChanged(b,a))
            return new(true, new Change.Modified(path,b,a), []);

        AlignmentNode Child(StructureNode? old, StructureNode? current, int? oldIndex = null, int? currentIndex = null)
        {
            var left = old is null ? null : parent.BeforePath!.Append(old.Segment);
            // Equal keys can have different spelling or provenance. Only reuse
            // a path when both the parent and the actual segment are shared.
            var right = current is null ? null
                : ReferenceEquals(parent.BeforePath, parent.AfterPath) && ReferenceEquals(old?.Segment, current.Segment)
                    ? left : parent.AfterPath!.Append(current.Segment);
            return new(old, current, left, right, oldIndex, currentIndex);
        }

        if(parent.MemberComparison is {} members)
        {
            return new(false,null,new DeferredInspectionList<AlignmentNode>(members.MemberCount,member=>
            {
                int slot=members.MemberIndex(member);
                var child=Child(b.Children[slot],a.Children[slot]);
                child.BindScalarChange(members.GetChange(parent.ElementIndex,member));
                return child;
            }));
        }

        if (b.Kind == GroupKind.Sequence)
        {
            if(b.HasSelectedPositions||a.HasSelectedPositions)
            {
                var positions=MatchPositions(b,a).ToArray();
                return new(false,null,new DeferredInspectionList<AlignmentNode>(positions.Length,i=>
                {
                    var (old,current)=positions[i];
                    return Child(old<0?null:b.Children[old],current<0?null:a.Children[current],
                        old<0?null:b.OriginalPosition(old),current<0?null:a.OriginalPosition(current));
                }));
            }
            int count = Math.Max(b.Children.Count, a.Children.Count);
            var typed=b.TypedElements is {} left && a.TypedElements is {} right
                ? left.BindComparison(right,path,Math.Min(b.Children.Count,a.Children.Count)) : null;
            return new(false, null, new DeferredInspectionList<AlignmentNode>(count, i =>
            {
                bool hasBefore = i < b.Children.Count, hasAfter = i < a.Children.Count;
                var child=Child(hasBefore ? b.Children[i] : null, hasAfter ? a.Children[i] : null,
                    hasBefore ? i : null, hasAfter ? i : null);
                child.BindElement(typed, i);
                return child;
            }),typed);
        }

        if (b.Kind == GroupKind.Object)
        {
            // The same bound layout gives both operands identical slots.
            // Use the ordinal comparison order, not the declaration order.
            if (b.Layout is { } layout && ReferenceEquals(layout, a.Layout))
            {
                var order = layout.Order;
                return new(false,null,new DeferredInspectionList<AlignmentNode>(order.Length,
                    i => Child(b.Children[order[i]], a.Children[order[i]])));
            }
            if (b.Children.Count == 1 && a.Children.Count == 1 && b.MemberIdentity(0).Equals(a.MemberIdentity(0)))
                return new(false,null,new DeferredInspectionList<AlignmentNode>(1,
                    _ => Child(b.Children[0], a.Children[0])));

            var bi = Enumerable.Range(0,b.Children.Count).ToDictionary(i=>b.MemberIdentity(i).Id,StringComparer.Ordinal);
            var ai = Enumerable.Range(0,a.Children.Count).ToDictionary(i=>a.MemberIdentity(i).Id,StringComparer.Ordinal);
            var ids = bi.Keys.Union(ai.Keys,StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            return new(false,null,new DeferredInspectionList<AlignmentNode>(ids.Length,i=>
                Child(bi.TryGetValue(ids[i],out int old)?b.Children[old]:null,
                    ai.TryGetValue(ids[i],out int current)?a.Children[current]:null)));
        }

        bool ordered = b.Kind == GroupKind.KeyedSequence;
        var pairs = b.AlignKeys(a);
        Change? reorder=null;
        if(ordered && pairs.Reordered)
        {
            // Materialize only surviving key segments, in original order.
            var oldSlots=new bool[b.Children.Count];
            var currentKeys=ImmutableArray.CreateBuilder<PathSegment.Key>();
            for(int i=0;i<pairs.Count;i++)
            {
                var (old,current)=pairs[i];
                if(old<0||current<0)continue;
                oldSlots[old]=true;
                currentKeys.Add(a.KeyIdentity(current));
            }
            var oldKeys=ImmutableArray.CreateBuilder<PathSegment.Key>(currentKeys.Count);
            for(int i=0;i<oldSlots.Length;i++)
                if(oldSlots[i])oldKeys.Add(b.KeyIdentity(i));
            reorder=new Change.Reordered(path,oldKeys.MoveToImmutable(),currentKeys.ToImmutable());
        }
        var keyedTyped=b.TypedElements is {} oldElements && a.TypedElements is {} newElements
            ? oldElements.BindComparison(newElements,path,pairs.Count,
                pairs.IsIdentity?null:i=>pairs[i]) : null;
        return new(false,reorder,new DeferredInspectionList<AlignmentNode>(pairs.Count,i=>
        {
            var (old,current) = pairs[i];
            var child=Child(old>=0?b.Children[old]:null,
                current>=0?a.Children[current]:null,
                ordered && old>=0 ? b.OriginalPosition(old) : null,
                ordered && current>=0 ? a.OriginalPosition(current) : null);
            child.BindElement(keyedTyped, i);
            return child;
        }),keyedTyped);
    }
}
