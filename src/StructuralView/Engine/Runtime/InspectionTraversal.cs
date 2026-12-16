using System.Diagnostics.CodeAnalysis;

namespace Immutive.StructuralView.Engine;

/// <summary>取得済みの値のツリーをたどり、ルート同士を比較します。</summary>
internal static partial class StructureNodeExtensions
{
    /// <summary>直下の子ノードを取得します。Scalarでは空配列を返します。</summary>
    /// <param name="node">走査対象。</param>
    public static ResultArray<StructureNode> GetChildren(this StructureNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node is StructureNode.Group group ? group.Children : default;
    }

    /// <summary>起点を含む全ノードを深さ優先先行順で遅延列挙します。各パスは起点からの相対パスです。</summary>
    /// <param name="node">走査の起点。</param>
    public static IEnumerable<(StructurePath Path, StructureNode Node)> EnumerateNodes(this StructureNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return Enumerate(node);
    }

    private static IEnumerable<(StructurePath Path, StructureNode Node)> Enumerate(StructureNode root, bool scalarsOnly = false)
    {
        var path = StructurePath.Root;
        yield return (path, root);
        if (root is not StructureNode.Group group) yield break;

        // Only ancestors with more children need a frame. Scalar siblings
        // can use the same cursor, without pushing and popping their parent.
        var frames = new Stack<(StructurePath Path, StructureNode.Group Group, int Next)>();
        int next = 0;
        while (true)
        {
            if (next >= group.Children.Length)
            {
                if (!frames.TryPop(out var frame)) yield break;
                (path, group, next) = frame;
                continue;
            }

            // Skip the element group as VisitStructure does. Reusable results must
            // read from the shared scalar slots and retain public paths.
            if (scalarsOnly && group.OriginalElements?.GetScalarMembers(next) is { } element)
            {
                next++;
                var prefix = path.Append(element.Segment);
                for (int i = 0; i < element.Members.Count; i++)
                {
                    var value = element.Members[i];
                    yield return (prefix.Append(value.Segment), value);
                }
                continue;
            }

            var child = group.Children[next++];
            var childPath = path.Append(child.Segment);
            yield return (childPath, child);
            if (child is not StructureNode.Group branch) continue;
            if (next < group.Children.Length) frames.Push((path, group, next));
            path = childPath;
            group = branch;
            next = 0;
        }
    }

    /// <summary>起点以下のScalarだけを相対パス付きで遅延列挙します。</summary>
    /// <param name="node">走査の起点。</param>
    public static IEnumerable<(StructurePath Path, StructureNode.Scalar Scalar)> EnumerateScalars(this StructureNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return Enumerate(node, scalarsOnly: true).Where(x => x.Node is StructureNode.Scalar)
            .Select(x => (x.Path, (StructureNode.Scalar)x.Node));
    }

    /// <summary>起点からの相対パスを解決します。存在するnull値と欠損を区別します。</summary>
    /// <param name="node">走査の起点。</param>
    /// <param name="path">起点からの相対パス。</param>
    /// <param name="result">成功時の元ノード。失敗時はnull。</param>
    public static bool TryGetNode(this StructureNode node, StructurePath path,
        [NotNullWhen(true)] out StructureNode? result)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(path);
        var current = node;
        foreach (var segment in path)
        {
            if (current is not StructureNode.Group group)
            {
                result = null;
                return false;
            }
            if (group.Kind == GroupKind.Sequence && segment is PathSegment.Index index)
            {
                int position=group.FindPosition(index.Position);
                if (position<0)
                {
                    result = null;
                    return false;
                }
                current = group.Children[position];
                continue;
            }
            if (group.Kind is GroupKind.Map or GroupKind.Set or GroupKind.KeyedSequence &&
                segment is PathSegment.Key key)
            {
                if (!group.TryFindKey(key,out int slot))
                {
                    result = null;
                    return false;
                }
                current = group.Children[slot];
                continue;
            }
            int memberIndex = group.Kind == GroupKind.Object && segment is PathSegment.Member member
                ? group.FindMember(member.Id) : -1;
            if (memberIndex < 0)
            {
                result = null;
                return false;
            }
            current = group.Children[memberIndex];
        }
        result = current;
        return true;
    }
}
