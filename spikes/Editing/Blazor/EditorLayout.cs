using Immutive.StructuralView.Editing;

namespace Immutive.StructuralView.Blazor;

// Paths are relative to the schema, never translated labels or row positions.
public sealed record EditorLayout(
    IReadOnlyDictionary<string, string[]> Order,
    IReadOnlyDictionary<string, Func<string, string>> Panels)
{
    internal Part[] Arrange(string parent, Part[] parts)
    {
        if (!Order.TryGetValue(parent, out var ids)) return parts;
        // Stable sort keeps unspecified/new fields in schema order at the end.
        return parts.OrderBy(p =>
        {
            int i = Array.IndexOf(ids, p.Id);
            return i >= 0 ? i : int.MaxValue;
        }).ToArray();
    }

    internal static IEnumerable<(string Parent, Cell Cell)> Fields(Group group, string path)
    {
        foreach (var part in group.Children)
        {
            if (part is Cell cell) yield return (path, cell);
            else if (part is Group nested)
            {
                foreach (var field in Fields(nested, path + "/" + nested.Id))
                    yield return field;
            }
            else throw new NotSupportedException("Place repeating tables at the root of the spike model.");
        }
    }
}
