namespace Immutive.StructuralView.Editing;

internal sealed class StaleEditException(string message) : InvalidOperationException(message);

internal interface ISequence
{
    ISequence Copy();
}

// Only edited paths own nodes. A batch copies just the sparse draft, never the model.
internal sealed class Node
{
    internal Dictionary<int, object?>? Values;
    internal Dictionary<int, string>? Invalid;
    internal Dictionary<int, Node>? Children;
    internal ISequence? Sequence;
    internal bool Empty => Values is not { Count: > 0 } && Invalid is not { Count: > 0 }
        && Children is not { Count: > 0 } && Sequence is null;
    internal bool Changed => Sequence != null || Values is { Count: > 0 } ||
        Children?.Values.Any(child => child.Changed) == true;
    internal bool HasErrors => Invalid is { Count: > 0 } || Children?.Values.Any(child => child.HasErrors) == true;
    internal Node Copy() => new()
    {
        Values = Values is null ? null : new(Values),
        Invalid = Invalid is null ? null : new(Invalid),
        Sequence = Sequence?.Copy(),
        Children = Children?.ToDictionary(p => p.Key, p => p.Value.Copy())
    };
}

internal sealed class Draft(DefinitionContext context, Action notify)
{
    internal DefinitionContext Context => context;
    internal Node? Root;
    internal bool Expired;
    internal bool Saving;
    internal bool Batching;
    internal bool BatchEdited;
    internal long Revision;
    internal int NextId;

    internal void Check(bool write = false)
    {
        if (Expired) throw new StaleEditException("The edit belongs to a previous snapshot.");
        if (write && Saving) throw new InvalidOperationException("Saving is in progress.");
    }

    internal void Publish()
    {
        Revision++;
        if (Batching) BatchEdited = true;
        else notify();
    }
}

internal sealed class Cursor(Draft draft, DefinitionPath path, Cursor? parent = null, int index = 0, Action? check = null)
{
    internal Draft Draft => draft;
    // Member slots and session row IDs identify a target independently of its display position.
    internal string Address(int slot) => parent is null ? slot.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : parent.Address(index) + "/" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
    // Row cursors share a definition path. Cache labels on the table, never row addresses.
    // 列定義は表内で共通。行のアドレスと表示言語は利用時に解決する。
    private sealed record ColumnInfo(string Id, Func<System.Globalization.CultureInfo, string> Label);
    private Dictionary<string, ColumnInfo?>? columns;

    internal EditMember? Describe(int slot, string id)
    {
        draft.Check();
        var column = parent != null && ReferenceEquals(parent.Path, path) ? parent.Column(id) : Resolve(id);
        return column is { } c ? new(c.Id, Address(slot), c.Label) : null;
    }

    private DefinitionPath Path => path;

    private ColumnInfo? Column(string id)
    {
        columns ??= new();
        if (!columns.TryGetValue(id, out var column)) columns.Add(id, column = Resolve(id));
        return column;
    }

    private ColumnInfo? Resolve(string id)
    {
        try
        {
            var field = draft.Context.Find(new([.. path.Steps, id]));
            return new(field.Reference.FieldId.Value, culture => field.GetDisplayName(new(culture, culture)));
        }
        catch (ArgumentException) { return null; } // Without removed this placement.
    }

    internal Cursor Member(int slot, string id, bool repeated = false)
    {
        DefinitionPath child = new([.. path.Steps, id]);
        return new(draft, repeated ? child.Element() : child, this, slot);
    }
    internal IEqualityComparer<T> Comparer<T>(string id) =>
        draft.Context.EditComparer<T>(new([.. path.Steps, id]));
    internal void CheckField(string id)
    {
        draft.Check(true);
        draft.Context.Find(new([.. path.Steps, id]));
    }

    internal Cursor Child(int id, Action? guard = null) => new(draft, path, this, id, guard);
    internal int NewId() => checked(--draft.NextId);
    internal Node? Find()
    {
        draft.Check();
        check?.Invoke();
        return parent is null ? draft.Root : parent.Find()?.Children?.GetValueOrDefault(index);
    }

    internal Node Ensure()
    {
        draft.Check(true);
        check?.Invoke();
        if (parent is null) return draft.Root ??= new();
        var children = parent.Ensure().Children ??= new();
        if (!children.TryGetValue(index, out var node)) children.Add(index, node = new());
        return node;
    }

    internal bool Revert()
    {
        draft.Check(true);
        if (Find() is null) return false;
        if (parent is null) draft.Root = null;
        else
        {
            parent.Find()!.Children!.Remove(index);
            parent.Prune();
        }
        return true;
    }

    internal void Prune()
    {
        if (Find() is { Empty: true }) Revert();
    }
}
