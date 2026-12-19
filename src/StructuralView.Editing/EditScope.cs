using System.ComponentModel;

namespace Immutive.StructuralView.Editing;

// The generator binds typed accessors to slots. No raw cursor escapes the runtime.
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class EditScope<T>
{
    private readonly Cursor cursor;
    internal EditScope(T original, Cursor cursor) => (Original, this.cursor) = (original, cursor);
    public T Original { get; }
    public EditMember? Describe(int index, string id) => cursor.Describe(index, id);
    public bool HasChanges => cursor.Find()?.Changed == true;
    public void Revert()
    {
        if (cursor.Revert()) cursor.Draft.Publish();
    }
    public EditField<V> Field<V>(int index, string id, V original) => new(cursor, index, id, original);
    public EditScope<V> Group<V>(int index, string id, V original) => new(original, cursor.Member(index, id));
    public EditRows<K,V,F> Rows<K,V,F>(int index, string id, IReadOnlyList<V> original,
        Func<V,K> key, Func<EditScope<V>,F> fields, Func<EditScope<V>,V> build) where K : notnull =>
        new(cursor.Member(index, id, true), original, key, fields, build);
}
