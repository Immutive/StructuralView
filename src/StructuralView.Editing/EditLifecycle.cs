namespace Immutive.StructuralView.Editing;

/// <summary>State of the asynchronous check for the current draft.</summary>
public enum EditCheckState
{
    /// <summary>No check is required.</summary>
    Disabled,
    /// <summary>The current draft has not been checked.</summary>
    Required,
    /// <summary>A check is running.</summary>
    Pending,
    /// <summary>The check finished. Consult Problems for its result.</summary>
    Completed,
    /// <summary>The check failed to complete.</summary>
    Failed,
}

public partial class EditSession<T, TFields> where T : class
{
    private int historyLimit;
    private LinkedList<Node?>? history;
    private LinkedListNode<Node?>? position;
    private Func<T, CancellationToken, Task<IReadOnlyList<EditProblem>>>? remote;
    private EditProblem[] remoteProblems = [];
    private long request;

    private void RequireIdle()
    {
        draft.Check(true);
        if (draft.Batching) throw new InvalidOperationException("Finish the batch first.");
    }

    /// <summary>Start a new history at the current draft. Zero disables history.</summary>
    public void EnableHistory(int capacity)
    {
        RequireIdle();
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        historyLimit = capacity;
        ResetHistory();
        Notify();
    }

    private void ResetHistory()
    {
        history = historyLimit > 0 ? new() : null;
        position = history?.AddLast(draft.Root?.Copy());
    }

    private void Edited()
    {
        InvalidateCheck();
        if (position != null && history != null)
        {
            while (position.Next != null) history.RemoveLast();
            position = history.AddLast(draft.Root?.Copy());
            if (history.Count - 1 > historyLimit) history.RemoveFirst();
        }
        Notify();
    }

    /// <summary>Whether an earlier draft is available for undo.</summary>
    public bool CanUndo => !IsSaving && !draft.Batching && position?.Previous != null;
    /// <summary>Whether an undone draft can be restored.</summary>
    public bool CanRedo => !IsSaving && !draft.Batching && position?.Next != null;
    /// <summary>Restore the previous history entry if available.</summary>
    public bool Undo() => Restore(position?.Previous);
    /// <summary>Reapply the most recently undone entry if available.</summary>
    public bool Redo() => Restore(position?.Next);

    private bool Restore(LinkedListNode<Node?>? target)
    {
        RequireIdle();
        if (target == null) return false;
        position = target;
        // Keep the session's ID counter monotone across branches of the history.
        // 履歴を戻しても追加行の識別子は再利用しない。
        draft.Root = target.Value?.Copy();
        draft.Revision++;
        cleanRows?.Clear();
        previewRules?.Clear();
        InvalidateCheck();
        Notify();
        return true;
    }

    /// <summary>Snapshot awaiting a decision on an external update.</summary>
    public T? ExternalUpdate { get; private set; }

    /// <summary>Supply the latest immutable instance. The host decides when to discard local edits.</summary>
    public void ObserveExternal(T latest)
    {
        ArgumentNullException.ThrowIfNull(latest);
        RequireIdle();
        var next = ReferenceEquals(latest, Original) ? null : latest;
        if (ReferenceEquals(ExternalUpdate, next)) return;
        ExternalUpdate = next;
        InvalidateCheck();
        Notify();
    }

    /// <summary>Discard the draft and accept the pending external value, if any.</summary>
    public bool ReloadExternal()
    {
        RequireIdle();
        if (ExternalUpdate is not { } value) return false;
        ReplaceBaseline(value);
        Notify();
        return true;
    }

    private void ReplaceBaseline(T value)
    {
        completed = null;
        cleanRows?.Clear();
        previewRules?.Clear();
        draft.Expired = true;
        Original = value;
        draft = new(context, Edited);
        ExternalUpdate = null;
        ResetHistory();
        InvalidateCheck();
    }

    /// <summary>Current asynchronous validation status.</summary>
    public EditCheckState AsyncState { get; private set; }

    private void InvalidateCheck()
    {
        request++;
        remoteProblems = [];
        AsyncState = remote == null ? EditCheckState.Disabled : EditCheckState.Required;
    }

    /// <summary>Require an explicit, current check before saving. Pass null to detach the validator.</summary>
    public void ValidateWithAsync(Func<T, CancellationToken, Task<IReadOnlyList<EditProblem>>>? validator)
    {
        RequireIdle();
        remote = validator;
        InvalidateCheck();
        Notify();
    }

    /// <summary>Validate an immutable candidate. Superseded results never update the session.</summary>
    public async Task ValidateAsync(CancellationToken cancellationToken = default)
    {
        RequireIdle();
        var check = remote ?? throw new InvalidOperationException("Configure an asynchronous validator first.");
        cancellationToken.ThrowIfCancellationRequested();
        if (HasInvalidInput || ExternalUpdate != null || Combine(CurrentValidation).Any(p => !p.Warning))
            return;
        var candidate = HasChanges ? build(Root) : Original;
        InvalidateCheck();
        var ticket = request;
        AsyncState = EditCheckState.Pending;
        try
        {
            Notify();
            if (ticket != request) return;
            var problems = await check(candidate, cancellationToken);
            if (ticket != request) return;
            cancellationToken.ThrowIfCancellationRequested();
            remoteProblems = problems.ToArray();
            AsyncState = EditCheckState.Completed;
        }
        catch (Exception) when (ticket != request) { return; }
        catch (OperationCanceledException)
        {
            AsyncState = EditCheckState.Required;
            throw;
        }
        catch
        {
            AsyncState = EditCheckState.Failed;
            throw;
        }
        finally
        {
            if (ticket == request) Notify();
        }
    }
}
