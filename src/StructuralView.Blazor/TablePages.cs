namespace Immutive.StructuralView.Blazor;

// Keep navigation local to a view. The session owns edits, including those outside the page.
internal sealed class TablePages
{
    internal Item? Reveal { get; set; }
    private readonly Dictionary<(string Address, string Panel, string Tab, bool Changes), int> positions = new();

    internal Page Get(string address, string panel, string tab, bool changes, int size, int count, int reveal = -1)
    {
        var key = (address, panel, tab, changes);
        int last = size > 0 && count > 0 ? (count - 1) / size : 0;
        int index = size > 0 && reveal >= 0 ? reveal / size : positions.GetValueOrDefault(key);
        positions[key] = index = Math.Min(index, last);
        return new(index, last, size, value => positions[key] = Math.Clamp(value, 0, last));
    }

    internal sealed record Page(int Index, int Last, int Size, Action<int> Move)
    {
        internal int Start => Index * Size;
    }
}
