using System.ComponentModel;

namespace Immutive.StructuralView.Editing;

// The generator binds typed accessors to slots. No raw cursor escapes the runtime.
/// <summary>Binds generated member slots to one part of the draft.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class EditScope<T>
{
    private readonly Cursor cursor;
    internal EditScope(T original, Cursor cursor) => (Original, this.cursor) = (original, cursor);
    /// <summary>Snapshot underlying this scope.</summary>
    public T Original { get; }
    /// <summary>Return placement information for the specified member slot, if exposed.</summary>
    public EditMember? Describe(int index, string id) => cursor.Describe(index, id);
    /// <summary>Whether this scope contains changes.</summary>
    public bool HasChanges => cursor.Find()?.Changed == true;
    /// <summary>Discard changes within this scope.</summary>
    public void Revert()
    {
        if (cursor.Revert()) cursor.Draft.Publish();
    }
    /// <summary>Bind a typed value to a schema slot.</summary>
    public EditField<V> Field<V>(int index, string id, V original) => new(cursor, index, id, original);
    /// <summary>Create the scope for a nested object.</summary>
    public EditScope<V> Group<V>(int index, string id, V original) => new(original, cursor.Member(index, id));
    /// <summary>Bind a keyed collection and its row reconstruction functions.</summary>
    public EditRows<K,V,F> Rows<K,V,F>(int index, string id, IReadOnlyList<V> original,
        Func<V,K> key, Func<EditScope<V>,F> fields, Func<EditScope<V>,V> build) where K : notnull =>
        new(cursor.Member(index, id, true), original, key, fields, build);
}
