using System.Globalization;

namespace Immutive.StructuralView;

public sealed partial class StructureSchema<T>
{
    /// <summary>再利用可能な定義の直下だけに追加します。既存の自己参照は元の定義を指し続けます。</summary>
    public StructureSchema<T> ExtendRoot(Action<StructureBuilder<T>> define)
    {
        ArgumentNullException.ThrowIfNull(define);
        var original = ReusableSchema();
        var next = new DefinitionContext(context.Family, source: context);
        next.KeepRecursiveChildren(this);
        var extended = original.ExtendRoot(builder => define(new(builder, next)));
        return FromSchema(Id, extended, next);
    }

    /// <summary>指定した宣言型の全配置に一つの値を追加し、配置を選ぶための項目を返します。</summary>
    public StructureSchema<T> ExtendAll<TItem, TValue>(string additionId, string id, Func<TItem, TValue> read,
        out StructureAddedField<TItem, TValue> field, Func<CultureInfo, string?>? label = null,
        StructureFieldContract? contract = null)
    {
        StructureAddedField<TItem, TValue>? added = null;
        var result = ExtendAll<TItem>(additionId, b => added = b.Scalar(id, read, label, contract));
        field = added!;
        return result;
    }

    /// <summary>共有定義の全配置に一つの値を追加し、配置を選ぶための項目を返します。</summary>
    public StructureSchema<T> ExtendShared<TItem, TValue>(StructureSchema<TItem> definition,
        string additionId, string id, Func<TItem, TValue> read, out StructureAddedField<TItem, TValue> field,
        Func<CultureInfo, string?>? label = null, StructureFieldContract? contract = null)
    {
        StructureAddedField<TItem, TValue>? added = null;
        var result = ExtendShared(definition, additionId, b => added = b.Scalar(id, read, label, contract));
        field = added!;
        return result;
    }
}

internal sealed partial class DefinitionContext
{
    internal void KeepRecursiveChildren<T>(StructureSchema<T> original)
    {
        foreach (var (id, member) in members)
        {
            if (!member.Self) continue;
            members[id] = member with { Self = false, StructureSchema = original, Context = original.Context };
            ImportRules(id, original.Context, repeated: true);
        }
    }
}
