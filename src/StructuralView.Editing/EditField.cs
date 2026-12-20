namespace Immutive.StructuralView.Editing;

/// <summary>A typed value in the draft with separate storage for unconverted text.</summary>
public sealed class EditField<T>
{
    private readonly Cursor cursor;
    private readonly int index;
    private readonly string id;
    private readonly IEqualityComparer<T> comparer;

    internal EditField(Cursor cursor, int index, string id, T original)
    {
        this.cursor = cursor;
        this.index = index;
        this.id = id;
        OriginalValue = original;
        comparer = cursor.Comparer<T>(id);
    }

    /// <summary>Schema field identifier for this placement.</summary>
    public string Id => cursor.Describe(index, id)?.Id ?? throw new InvalidOperationException("Excluded field.");
    /// <summary>Typed value before draft edits.</summary>
    public T OriginalValue { get; }
    /// <summary>Latest successfully converted value, or the original value if unchanged.</summary>
    public T Value => cursor.Find()?.Values is { } map && map.TryGetValue(index, out var value)
        ? (T)value! : OriginalValue;
    /// <summary>Whether the draft holds a replacement value.</summary>
    public bool IsChanged => cursor.Find()?.Values?.ContainsKey(index) == true;
    /// <summary>Text that could not be converted, or null.</summary>
    public string? InvalidText => cursor.Find()?.Invalid?.GetValueOrDefault(index);

    internal string Address => cursor.Address(index);

    /// <summary>Bind to a view. Omitting the parser limits the cell to reading.</summary>
    public EditCell Bind(Func<EditAccess> access, Func<T, string> format,
        Func<string, (bool Success, T Value)>? parse = null) =>
        EditCell.Bind(cursor.Draft, this, access, format, parse);

    /// <summary>Create a diagnostic addressed to this field in its current row.</summary>
    public EditProblem Problem(string message, bool warning = false)
    {
        _ = cursor.Find(); // Reject stale row and generation before attaching a diagnostic.
        return new(Address, message, warning);
    }

    /// <summary>Replace the draft value. A value equal to the original under the schema comparer reverts the edit.</summary>
    public void Set(T value)
    {
        cursor.CheckField(id);
        if (comparer.Equals(OriginalValue, value)) { Revert(); return; }
        if (InvalidText is null && IsChanged && comparer.Equals(Value, value)) return;
        var node = cursor.Ensure();
        node.Invalid?.Remove(index);
        (node.Values ??= new())[index] = value;
        cursor.Draft.Publish();
    }

    // A failed conversion preserves the previous typed value for dependent views.
    /// <summary>Parse text and return success. On failure, preserve the last typed value.</summary>
    public bool SetInput(string text, Func<string, (bool Success, T Value)> parse)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parse);
        cursor.CheckField(id);
        var (success, value) = parse(text);
        if (success) Set(value);
        else if (InvalidText != text)
        {
            (cursor.Ensure().Invalid ??= new())[index] = text;
            cursor.Draft.Publish();
        }
        return success;
    }

    /// <summary>Remove both the typed change and any invalid input for this field.</summary>
    public void Revert()
    {
        cursor.CheckField(id);
        var node = cursor.Find();
        if (node is null) return;
        bool changed = node.Values?.Remove(index) == true;
        if (node.Invalid?.Remove(index) == true || changed)
        {
            cursor.Prune();
            cursor.Draft.Publish();
        }
    }
}
