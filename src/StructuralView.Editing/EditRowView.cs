namespace Immutive.StructuralView.Editing;

/// <summary>A view is a query over one session table. It never reorders the draft.</summary>
public abstract class EditRowView
{
    private protected EditRowView() { }
    internal abstract (Draft Draft, string Address) Source { get; }
    internal abstract IEnumerable<(object Key, string? Group)> Order();

    /// <summary>Returns null for a different table, and an empty list for an empty match.</summary>
    public IReadOnlyList<(K Key, string? Group)>? Project<K, V, F>(EditRows<K, V, F> table) where K : notnull
    {
        ArgumentNullException.ThrowIfNull(table);
        if (Source != table.Source) return null;
        return Order().Select(r => ((K)r.Key, r.Group)).ToArray();
    }
}

/// <summary>Call Rows after a change to read the full result, independent of paging.</summary>
public sealed class EditRowView<K, F> : EditRowView where K : notnull
{
    private readonly Func<(Draft, string)> source;
    private readonly Func<IEnumerable<(K Key, F Fields, string? Group)>> query;

    internal EditRowView(Func<(Draft, string)> source, Func<IEnumerable<(K, F, string?)>> query)
        => (this.source, this.query) = (source, query);

    internal override (Draft Draft, string Address) Source => source();
    internal override IEnumerable<(object Key, string? Group)> Order() =>
        query().Select(row => ((object)row.Key, row.Group));

    /// <summary>Membership and order are captured now. Fields remain live until removed or saved.</summary>
    public IReadOnlyList<(K Key, F Fields, string? Group)> Rows() => query().ToArray();
}
