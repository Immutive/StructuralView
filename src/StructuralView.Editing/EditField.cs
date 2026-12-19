namespace Immutive.StructuralView.Editing;

public sealed class EditField<T>
{
    private readonly Cursor cursor;
    private readonly int index;
    private readonly IEqualityComparer<T> comparer;

    internal EditField(Cursor cursor, int index, string id, T original)
    {
        this.cursor = cursor;
        this.index = index;
        OriginalValue = original;
        comparer = cursor.Comparer<T>(id);
    }

    public T OriginalValue { get; }
    public T Value => cursor.Find()?.Values is { } map && map.TryGetValue(index, out var value)
        ? (T)value! : OriginalValue;
    public bool IsChanged => cursor.Find()?.Values?.ContainsKey(index) == true;
    public string? InvalidText => cursor.Find()?.Invalid?.GetValueOrDefault(index);

    public void Set(T value)
    {
        cursor.Draft.Check(true);
        if (comparer.Equals(OriginalValue, value)) { Revert(); return; }
        if (InvalidText is null && IsChanged && comparer.Equals(Value, value)) return;
        var node = cursor.Ensure();
        node.Invalid?.Remove(index);
        (node.Values ??= new())[index] = value;
        cursor.Draft.Publish();
    }

    // A failed conversion preserves the previous typed value for dependent views.
    public bool SetInput(string text, Func<string, (bool Success, T Value)> parse)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parse);
        cursor.Draft.Check(true);
        var (success, value) = parse(text);
        if (success) Set(value);
        else if (InvalidText != text)
        {
            (cursor.Ensure().Invalid ??= new())[index] = text;
            cursor.Draft.Publish();
        }
        return success;
    }

    public void Revert()
    {
        cursor.Draft.Check(true);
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
