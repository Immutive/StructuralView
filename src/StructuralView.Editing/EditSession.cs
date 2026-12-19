using System.ComponentModel;

namespace Immutive.StructuralView.Editing;

/// <summary>One serialized writer. Observers run on the notifying thread and own their subscriptions.</summary>
public sealed class EditSession<T, TFields> where T : class
{
    private readonly DefinitionContext context;
    private readonly Func<EditScope<T>, TFields> fields;
    private readonly Func<EditScope<T>, T> build;
    private Draft draft;
    private EditScope<T> Root => new(Original, new Cursor(draft, new([])));

    [EditorBrowsable(EditorBrowsableState.Never)]
    public EditSession(StructureSchema<T> schema, StructureSchema<T> definition, T original,
        Func<EditScope<T>, TFields> fields, Func<EditScope<T>, T> build)
    {
        ArgumentNullException.ThrowIfNull(original);
        definition.Context.RequireFamily(schema.Context);
        if (schema.PreparedSelection != null) throw new ArgumentException("Editing requires a full schema.", nameof(schema));
        context = schema.Context;
        this.fields = fields;
        this.build = build;
        Original = original;
        draft = new(context, Notify);
    }

    public T Original { get; private set; }
    public TFields Fields => fields(Root);
    public bool HasChanges => draft.Root?.Changed == true;
    public bool HasInvalidInput => draft.Root?.HasErrors == true;
    public bool IsSaving => draft.Saving;
    public event EventHandler? Changed;
    private void Notify() => Changed?.Invoke(this, EventArgs.Empty);
    public void Revert() => Root.Revert();

    /// <summary>Coalesce synchronous writes. An exception restores the prior draft.</summary>
    public void Batch(Action<TFields> update)
    {
        ArgumentNullException.ThrowIfNull(update);
        draft.Check(true);
        if (draft.Batching) throw new InvalidOperationException("Nested batches are not supported.");
        var saved = draft.Root?.Copy();
        var revision = draft.Revision;
        draft.Batching = true;
        try { update(Fields); }
        catch
        {
            draft.Root = saved;
            draft.Revision = revision;
            throw;
        }
        finally { draft.Batching = false; }
        if (draft.Revision != revision) Notify();
    }

    public bool TryBuild(out T candidate, out Exception? error, Func<Exception, bool>? expected = null)
    {
        if (HasInvalidInput)
        {
            candidate = default!;
            error = new FormatException("Resolve invalid inputs before building.");
            return false;
        }
        try
        {
            candidate = HasChanges ? build(Root) : Original;
            error = null;
            return true;
        }
        catch (Exception ex) when (expected?.Invoke(ex) == true)
        {
            candidate = default!;
            error = ex;
            return false;
        }
    }

    /// <summary>Return the accepted snapshot, or null on rejection or conflict.</summary>
    public async Task<bool> CommitAsync(Func<T, CancellationToken, Task<T?>> save,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(save);
        draft.Check(true);
        if (draft.Batching) throw new InvalidOperationException("Finish the batch before committing.");
        cancellationToken.ThrowIfCancellationRequested();
        if (!HasChanges || HasInvalidInput) return false;
        draft.Saving = true;
        try
        {
            Notify();
            var accepted = await save(build(Root), cancellationToken);
            if (accepted is null) return false;
            draft.Expired = true;
            Original = accepted;
            draft = new(context, Notify);
            return true;
        }
        finally
        {
            draft.Saving = false;
            Notify();
        }
    }
}
