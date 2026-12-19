using System.Globalization;

namespace Immutive.StructuralView.Editing;

// UI-independent bindings. A host supplies the creation policy for new rows.
public abstract record Part(string Id);
public sealed record Group(string Id, Part[] Children) : Part(Id);
public sealed record Row(int Token, bool Added, bool Moved, Part[] Cells, Action<int> Move,
    Action Remove, Action Restore);
public sealed record Table(string Id, int Count, Func<int, Row> At, Func<int, int> Locate, int Removed, bool Changed, Action Reset) : Part(Id)
{
    public Func<int, object?>? Preview { get; init; }
    public Func<int, string>? GroupAt { get; init; }
    internal Func<int,int>? TokenAt { get; init; }
    public bool IsView { get; init; }
}
public sealed record Cell(string Id, object? Value, object? Original, bool Changed,
    Func<string, bool>? TrySet, Action? Restore) : Part(Id)
{
    public Func<string,bool>? CanSet { get; init; }
    public static Cell Read(string id, object? value) => new(id, value, value, false, null, null);
    public static Cell Bind<T>(string id, Field<T> field)
    {
        bool Set(string text, bool apply)
        {
            object value;
            if (typeof(T) == typeof(int) && int.TryParse(text, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int integer)) value = integer;
            else if (typeof(T) == typeof(decimal) && decimal.TryParse(text,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal number)) value = number;
            else if (typeof(T) == typeof(string)) value = text;
            else return false;
            if (apply) field.Set((T)value);
            return true;
        }
        if (typeof(T) != typeof(int) && typeof(T) != typeof(decimal) && typeof(T) != typeof(string))
            throw new NotSupportedException($"No editor for {id}");
        return new(id, field.Value, field.OriginalValue, field.IsChanged, text => Set(text, true), field.Revert)
            { CanSet = text => Set(text, false) };
    }

    // Only build display bindings for requested rows. Read derived values from the edited row.
    public static Table Repeat<K,T,F>(string id, Rows<K,T,F> rows,
        Func<T,K> key, Func<F,T,Part[]> describe) where K : notnull
    {
        int TokenAt(int i) => (uint)i < (uint)rows.Count ? rows.TokenAt(i)
            : throw new InvalidOperationException("Stale row");
        Row At(int i)
        {
            int token = TokenAt(i);
            T item = rows.PreviewAt(i);
            var k = key(item);
            void Apply(Action action)
            {
                if (rows.Locate(token) < 0) throw new InvalidOperationException("Removed row");
                action();
            }
            return new(token, token < 0, token >= 0 && token != i,
                describe(rows.At(i), item), index => Apply(() => rows.Move(k, index)),
                () => Apply(() => rows.Remove(k)), () => Apply(() => rows.Revert(k)));
        }
        return new(id, rows.Count, At, rows.Locate, rows.Removed, rows.Changed, rows.RevertAll) { TokenAt = TokenAt, Preview = i => rows.PreviewAt(i) };
    }
}
