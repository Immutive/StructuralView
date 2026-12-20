using System.ComponentModel;

namespace Immutive.StructuralView.Editing;

/// <summary>A diagnostic addressed to a draft member, or to the session when Target is empty.</summary>
public sealed record EditProblem(string Target, string Message, bool Warning = false)
{
    /// <summary>Stable identifier for translating a declared rule. Manual diagnostics may omit it.</summary>
    public string? Code { get; init; }
    internal ValidationText? Text { get; init; }

    /// <summary>Use this view's language, falling back to the original diagnostic.</summary>
    public string GetMessage(System.Globalization.CultureInfo language) => Text?.Read(language) ?? Message;
}

/// <summary>One serialized writer. Observers run on the notifying thread and own their subscriptions.</summary>
public partial class EditSession<T, TFields> where T : class
{
    private readonly DefinitionContext context;
    private readonly StructureSchema<T> schema;
    private Func<bool, EditValidation<T>>? readValidation;
    private Dictionary<string, HashSet<int>>? cleanRows;
    private RuleCache? previewRules;
    private Action<EditValidation<T>, T>? completeValidation;
    private (Draft Draft, long Revision, EditValidation<T> Result)? completed;
    private readonly Func<EditScope<T>, TFields> fields;
    private readonly Func<EditScope<T>, T> build;
    private Draft draft;
    private Func<TFields, IEnumerable<EditProblem>>? validate;
    private EditScope<T> Root => new(Original, new Cursor(draft, new([])));

    /// <summary>Create a session from its schema, definition, original model and reconstruction functions.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public EditSession(StructureSchema<T> schema, StructureSchema<T> definition, T original,
        Func<EditScope<T>, TFields> fields, Func<EditScope<T>, T> build)
    {
        ArgumentNullException.ThrowIfNull(original);
        definition.Context.RequireFamily(schema.Context);
        if (schema.PreparedSelection != null) throw new ArgumentException("Editing requires a full schema.", nameof(schema));
        this.schema = schema;
        context = schema.Context;
        this.fields = fields;
        this.build = build;
        Original = original;
        draft = new(context, Edited);
    }

    /// <summary>Identify a repeat outside other collections, with the same schema checks as field binding.</summary>
    public string RepeatId<V>(StructureRepeat<T, V> repeat)
    {
        ArgumentNullException.ThrowIfNull(repeat);
        var id = repeat.Validate(context).Reference.FieldId.Value;
        if (repeat.OuterSelectors.Length != 0)
            throw new ArgumentException("Select a table outside other collections.", nameof(repeat));
        return id;
    }

    /// <summary>Filter in storage order, then group by first occurrence. Use only permitted data in labels.</summary>
    public EditRowView<K, R> RowView<K, V, R>(Func<TFields, EditRows<K, V, R>> table,
        Func<R, bool>? filter = null, Func<R, string?>? group = null) where K : notnull =>
        RowView<K, V, R, int>(table, null, false, filter, group);

    /// <summary>Evaluate the sort key once per match and keep storage order for ties.</summary>
    public EditRowView<K, R> RowView<K, V, R, S>(Func<TFields, EditRows<K, V, R>> table,
        Func<R, S>? orderBy, bool descending, Func<R, bool>? filter = null,
        Func<R, string?>? group = null, IComparer<S>? comparer = null) where K : notnull
    {
        ArgumentNullException.ThrowIfNull(table);
        return new(() => table(Fields).Source, Query);

        IEnumerable<(K, R, string?)> Query()
        {
            var result = table(Fields).ViewRows();
            if (filter != null) result = result.Where(r => filter(r.Fields));
            if (orderBy != null)
                result = descending ? result.OrderByDescending(r => orderBy(r.Fields), comparer)
                                    : result.OrderBy(r => orderBy(r.Fields), comparer);
            var labeled = result.Select(r => (r.Key, r.Fields, Group: group?.Invoke(r.Fields)));
            return group == null ? labeled : labeled.GroupBy(r => r.Group).SelectMany(g => g);
        }
    }

    /// <summary>Describe a group shown as one table column with its own detail editor.</summary>
    public EditGroupColumn<T> GroupColumn<V>(StructureGroup<T, V> group,
        Func<Func<StructureSelection<T>, string?>, string> summarize)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(summarize);
        var placement = group.Placement;
        placement.Validate(context);
        if (!placement.HasElementSelectors || !placement.SelectsAll)
            throw new ArgumentException("Select a group through All() on its table.", nameof(group));
        var definition = context;
        return new(definition.Find(placement.Prefix).Reference.FieldId.Value,
            field => Identify(definition, field), summarize);
    }

    /// <summary>Resolve the schema identifier for a field selection.</summary>
    public string FieldId(StructureSelection<T> selection) => Identify(context, selection);

    private static string Identify(DefinitionContext context, StructureSelection<T> selection)
    {
        var bound = selection.Bind(context);
        if (bound.ElementSelectors.Any(s => !s.SelectsAll))
            throw new ArgumentException("Use All() for a column definition.", nameof(selection));
        return bound.Reference.FieldId.Value;
    }

    /// <summary>Most recently accepted immutable snapshot.</summary>
    public T Original { get; private set; }
    /// <summary>Typed access to the current draft.</summary>
    public TFields Fields => fields(Root);
    /// <summary>Whether the draft contains pending changes.</summary>
    public bool HasChanges => draft.Root?.Changed == true;
    /// <summary>Whether any input text still needs conversion.</summary>
    public bool HasInvalidInput => draft.Root?.HasErrors == true;
    /// <summary>Whether a commit is in progress.</summary>
    public bool IsSaving => draft.Saving;
    /// <summary>Raised synchronously on the thread changing session state.</summary>
    public event EventHandler? Changed;
    private void Notify()
    {
        if (completed is { } last && (last.Draft != draft || last.Revision != draft.Revision)) completed = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Discard changes to the current draft.</summary>
    public void Revert() => Root.Revert();

    private EditValidation<T>? CurrentValidation =>
        completed is { } last && last.Draft == draft && last.Revision == draft.Revision
            ? last.Result : readValidation?.Invoke(true);

    /// <summary>Declared rules for this draft. Instance errors are available after a build during commit.</summary>
    public StructureValidationResult? Validation => CurrentValidation?.Result;

    /// <summary>Current declared, manual and asynchronous diagnostics. Check HasInvalidInput separately.</summary>
    public IReadOnlyList<EditProblem> Problems => remoteProblems.Length == 0 || draft.Batching
        ? Combine(CurrentValidation) : [.. Combine(CurrentValidation), .. remoteProblems];

    private EditProblem[] Combine(EditValidation<T>? result)
    {
        var manual = validate?.Invoke(Fields);
        return result is null ? manual?.ToArray() ?? [] : [.. result.Problems, .. manual ?? []];
    }

    /// <summary>Run schema validation alongside the application's ValidateWith rules.</summary>
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Preserve model members, validation attributes and rule methods.")]
    public void EnableValidation()
    {
        draft.Check(true);
        if (draft.Batching) throw new InvalidOperationException("Finish the batch before enabling validation.");
        if (readValidation != null) return;
        if (Fields is not IEditFields) throw new NotSupportedException("Validation requires visitable edit fields.");
        InvalidateCheck();
        cleanRows = new();
        previewRules = new();
        readValidation = preview =>
        {
            var result = new EditValidation<T>(schema, preview ? cleanRows : null, preview ? previewRules : null);
            result.Read((IEditFields)(object)Fields!);
            return result;
        };
        completeValidation = static (result, candidate) => result.Complete(candidate);
        Notify();
    }

    /// <summary>Register application rules that run alongside declared validation.</summary>
    public void ValidateWith(Func<TFields, IEnumerable<EditProblem>> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        draft.Check(true);
        if (draft.Batching) throw new InvalidOperationException("Finish the batch before replacing rules.");
        InvalidateCheck();
        validate = rules;
        Notify();
    }

    /// <summary>Reevaluate dependent view state after external conditions change.</summary>
    public void Refresh()
    {
        cleanRows?.Clear();
        previewRules?.Clear();
        draft.Revision++;
        if (draft.Batching) return;
        InvalidateCheck();
        Notify();
    }

    /// <summary>Apply a rectangular paste atomically or leave the draft unchanged.</summary>
    public PasteResult Paste(EditRange range, string text, Func<Exception, bool>? expected = null)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(text);
        if (IsSaving) return PasteResult.Denied;
        try
        {
            Batch(fields =>
            {
                try { range.Apply(draft, text); }
                catch (StaleEditException) { throw new EditRange.Rejected(PasteResult.Stale); }
                var check = readValidation?.Invoke(false);
                if (Combine(check).Any(p => !p.Warning) || !TryBuild(out var candidate, out _, expected))
                    throw new EditRange.Rejected(PasteResult.Invalid);
                if (check != null) completeValidation!(check, candidate);
                if (check?.Result.IsValid == false)
                    throw new EditRange.Rejected(PasteResult.Invalid);
            });
            return PasteResult.Applied;
        }
        catch (EditRange.Rejected e) { return e.Reason; }
    }

    /// <summary>Coalesce synchronous writes. An exception restores the prior draft.</summary>
    public void Batch(Action<TFields> update)
    {
        ArgumentNullException.ThrowIfNull(update);
        draft.Check(true);
        if (draft.Batching) throw new InvalidOperationException("Nested batches are not supported.");
        var saved = draft.Root?.Copy();
        var revision = draft.Revision;
        draft.BatchEdited = false;
        draft.Batching = true;
        try { update(Fields); }
        catch
        {
            draft.Root = saved;
            draft.Revision = revision;
            throw;
        }
        finally { draft.Batching = false; }
        if (draft.BatchEdited) Edited();
        else if (draft.Revision != revision)
        {
            InvalidateCheck();
            Notify();
        }
    }

    /// <summary>Probe construction without saving. This does not establish that validation passed.</summary>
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
    public Task<bool> CommitAsync(Func<T, CancellationToken, Task<T?>> save,
        CancellationToken cancellationToken = default) => CommitCore(save, false, cancellationToken);

    /// <summary>Commit after confirming warnings. Errors still block saving.</summary>
    public Task<bool> CommitConfirmedAsync(Func<T, CancellationToken, Task<T?>> save,
        CancellationToken cancellationToken = default) => CommitCore(save, true, cancellationToken);

    private async Task<bool> CommitCore(Func<T, CancellationToken, Task<T?>> save,
        bool confirmed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(save);
        draft.Check(true);
        if (draft.Batching) throw new InvalidOperationException("Finish the batch before committing.");
        cancellationToken.ThrowIfCancellationRequested();
        if (!HasChanges || HasInvalidInput || ExternalUpdate != null ||
            AsyncState is not (EditCheckState.Disabled or EditCheckState.Completed) ||
            remoteProblems.Any(p => !p.Warning || !confirmed)) return false;
        draft.Saving = true;
        try
        {
            Notify();
            bool Blocks(EditProblem problem) => !problem.Warning || !confirmed;
            var check = readValidation?.Invoke(false);
            if (check != null && Combine(check).Any(Blocks))
            {
                check.ReleaseInputs();
                completed = (draft, draft.Revision, check);
                return false;
            }
            var candidate = build(Root);
            if (check != null)
            {
                completeValidation!(check, candidate);
                completed = (draft, draft.Revision, check);
                if (check.Problems.Any(Blocks)) return false;
            }
            else if (Problems.Any(Blocks)) return false;
            cancellationToken.ThrowIfCancellationRequested();
            var accepted = await save(candidate, cancellationToken);
            if (accepted is null) return false;
            ReplaceBaseline(accepted);
            return true;
        }
        finally
        {
            draft.Saving = false;
            Notify();
        }
    }
}
