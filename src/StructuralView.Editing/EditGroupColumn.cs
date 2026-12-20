namespace Immutive.StructuralView.Editing;

/// <summary>A group placement and its summary. A missing or protected input resolves to null.</summary>
public sealed class EditGroupColumn<T> where T : class
{
    private readonly Func<StructureSelection<T>, string> identify;
    private readonly Func<Func<StructureSelection<T>, string?>, string> summarize;

    internal EditGroupColumn(string id, Func<StructureSelection<T>, string> identify,
        Func<Func<StructureSelection<T>, string?>, string> summarize) =>
        (Id, this.identify, this.summarize) = (id, identify, summarize);

    /// <summary>Schema identifier of the group represented by this column.</summary>
    public string Id { get; }

    /// <summary>Resolve editable field bindings for one group instance, including read-only inputs.</summary>
    public string Format(Func<string, EditCell?> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        return summarize(selection =>
        {
            var cell = resolve(identify(selection));
            return cell is { Access.CanCopy: true, IsInvalid: false } ? cell.Text : null;
        });
    }
}
