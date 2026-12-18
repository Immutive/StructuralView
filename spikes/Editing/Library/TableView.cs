namespace Immutive.StructuralView.Editing;

// One ordered selection for all consumers, independent of the current page.
// Never retain a source index across refreshes.
public sealed class TableView<T>
{
    public IReadOnlyList<T> Items { get; private set; } = Array.Empty<T>();

    public Table Select(Table source, Func<T,bool> matches, Func<T,IComparable>? sort,
        bool descending, Func<T,string>? group)
    {
        var read = source.Preview ?? throw new InvalidOperationException("A preview is required");
        var selected = Enumerable.Range(0, source.Count)
            .Select(index => (Index: index, Value: (T)read(index)!))
            .Where(row => matches(row.Value));
        if (sort != null)
            selected = descending ? selected.OrderByDescending(row => sort(row.Value))
                                  : selected.OrderBy(row => sort(row.Value));
        // LINQ's stable ordering retains the selected sort within each group.
        if (group != null) selected = selected.OrderBy(row => group(row.Value), StringComparer.Ordinal);
        var rows = selected.ToArray();
        Items = Array.AsReadOnly(rows.Select(r => r.Value).ToArray());
        return source with
        {
            IsView = true,
            Count = rows.Length,
            At = index => source.At(rows[index].Index),
            Preview = index => rows[index].Value,
            Locate = token =>
            {
                int position = source.Locate(token);
                return Array.FindIndex(rows, r => r.Index == position);
            },
            GroupAt = group == null ? null : index => group(rows[index].Value)
        };
    }
}
