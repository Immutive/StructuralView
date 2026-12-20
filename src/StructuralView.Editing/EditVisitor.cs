using System.Globalization;

namespace Immutive.StructuralView.Editing;

/// <summary>A schema paired with its generated, strongly typed session factory.</summary>
public sealed record EditDefinition<T, TFields>(StructureSchema<T> Schema, Func<T, EditSession<T, TFields>> Begin)
    where T : class where TFields : IEditFields;

/// <summary>Generated fields that can be traversed by an editor or validator.</summary>
public interface IEditFields
{
    /// <summary>Present the fields of this scope to the visitor.</summary>
    void Visit(IEditVisitor visitor);
}

/// <summary>Id identifies the schema placement. Address includes session row identities.</summary>
public sealed record EditMember(string Id, string Address, Func<CultureInfo, string> Label);

/// <summary>Receives typed bindings for each kind of draft member.</summary>
public interface IEditVisitor
{
    /// <summary>Visit an editable scalar.</summary>
    void Field<V>(EditMember member, EditField<V> field, bool nullable);
    /// <summary>Visit a display-only value with a deferred reader.</summary>
    void Display<V>(EditMember member, Func<V> read);
    /// <summary>Visit the fields of a nested group.</summary>
    void Group(EditMember member, IEditFields fields);
    /// <summary>Visit a keyed collection and its row bindings.</summary>
    void Table<K, T, F>(EditMember member, EditRows<K, T, F> rows, bool scalarRows) where K : notnull where F : IEditFields;
}

/// <summary>A structural change to a collection.</summary>
public enum RowOperation
{
    /// <summary>Inserted a row.</summary>
    Added,
    /// <summary>Deleted a row.</summary>
    Removed,
    /// <summary>Changed the relative order of a surviving row.</summary>
    Moved,
}
/// <summary>A structural change keyed by row, with positions on each side where present.</summary>
public sealed record RowChange<K>(K Key, RowOperation Operation, int? Before, int? After);
