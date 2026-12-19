using System.Globalization;

namespace Immutive.StructuralView.Editing;

/// <summary>A schema paired with its generated, strongly typed session factory.</summary>
public sealed record EditDefinition<T, TFields>(StructureSchema<T> Schema, Func<T, EditSession<T, TFields>> Begin)
    where T : class where TFields : IEditFields;

public interface IEditFields
{
    void Visit(IEditVisitor visitor);
}

/// <summary>Id identifies the schema placement. Address includes session row identities.</summary>
public sealed record EditMember(string Id, string Address, Func<CultureInfo, string> Label);

public interface IEditVisitor
{
    void Field<V>(EditMember member, EditField<V> field, bool nullable);
    void Display<V>(EditMember member, Func<V> read);
    void Group(EditMember member, IEditFields fields);
    void Table<K, T, F>(EditMember member, EditRows<K, T, F> rows, bool scalarRows) where K : notnull where F : IEditFields;
}

public enum RowOperation { Added, Removed, Moved }
public sealed record RowChange<K>(K Key, RowOperation Operation, int? Before, int? After);
