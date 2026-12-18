using System.Globalization;

namespace Immutive.StructuralView.Editing;

// UI-independent bindings. A host supplies the creation policy for new rows.
public abstract record Part(string Id);
public sealed record Group(string Id, Part[] Children) : Part(Id);
public sealed record Row(int Token, bool Added, bool Moved, Part[] Cells, Action<int> Move,
    Action Remove, Action Restore);
public sealed record Table(string Id, Row[] Rows, int Removed, Action Reset) : Part(Id);
public sealed record Cell(string Id, object? Value, object? Original, bool Changed,
    Func<string, bool>? TrySet, Action? Restore) : Part(Id)
{
    public static Cell Read(string id, object? value) => new(id, value, value, false, null, null);
    public static Cell Bind<T>(string id, Field<T> field)
    {
        bool Set(string text)
        {
            object value;
            if (typeof(T) == typeof(int) && int.TryParse(text, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int integer)) value = integer;
            else if (typeof(T) == typeof(decimal) && decimal.TryParse(text,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal number)) value = number;
            else if (typeof(T) == typeof(string)) value = text;
            else return false;
            field.Set((T)value);
            return true;
        }
        if (typeof(T) != typeof(int) && typeof(T) != typeof(decimal) && typeof(T) != typeof(string))
            throw new NotSupportedException($"No editor for {id}");
        return new(id, field.Value, field.OriginalValue, field.IsChanged, Set, field.Revert);
    }

    public static Table Repeat<K,T,F>(string id, Rows<K,T,F> rows, IReadOnlyList<T> candidate,
        Func<T,K> key, Func<F,T,Part[]> describe) where K : notnull
    {
        var items = new Row[candidate.Count];
        int added = 0;
        for (int i = 0; i < items.Length; i++)
        {
            T item = candidate[i];
            var k = key(item);
            int token = rows.TokenAt(i);
            if (token < 0) added++;
            items[i] = new(token, token < 0, token >= 0 && token != i,
                describe(rows.At(i), item), index => rows.Move(k, index),
                () => rows.Remove(k), () => rows.Revert(k));
        }
        return new(id, items, rows.OriginalCount - items.Length + added, rows.RevertAll);
    }
}
