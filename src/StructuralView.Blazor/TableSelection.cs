using Immutive.StructuralView.Editing;

namespace Immutive.StructuralView.Blazor;

// Selection coordinates are only used to resolve the visible rectangle at the start of an action.
// EditRange itself captures the actual session and row handles before awaiting the clipboard.
internal sealed class TableSelection
{
    internal int FromRow { get; set; } = 1;
    internal int ToRow { get; set; } = 1;
    internal int FromColumn { get; set; } = 1;
    internal int ToColumn { get; set; } = 1;

    internal EditRange? Resolve(Item[][] rows, Item[] columns, bool copying)
    {
        if (FromRow < 1 || ToRow > rows.Length || FromRow > ToRow ||
            FromColumn < 1 || ToColumn > columns.Length || FromColumn > ToColumn) return null;
        var cells = new List<EditCell[]>();
        foreach (var row in rows[(FromRow - 1)..ToRow])
        {
            var line = new List<EditCell>();
            foreach (var column in columns[(FromColumn - 1)..ToColumn])
            {
                var input = row.FirstOrDefault(i => i.Member.Id == column.Member.Id)?.Input;
                if (input is null || !(copying ? input.Access.CanCopy : input.Access.CanEdit)) return null;
                line.Add(input.Binding.Cell);
            }
            cells.Add(line.ToArray());
        }
        return new(cells);
    }
}
