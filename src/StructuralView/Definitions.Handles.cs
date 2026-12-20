namespace Immutive.StructuralView;

public static partial class StructureSchema
{
    /// <summary>スキーマを定義し、コールバックが返した項目や項目の組を受け取ります。</summary>
    /// <remarks>ラムダの引数に StructureBuilder&lt;T&gt; を指定すると、モデルと戻り値の型を推論できます。</remarks>
    public static StructureSchema<T> Define<T, TFields>(string id, Func<StructureBuilder<T>, TFields> define,
        out TFields fields)
    {
        ArgumentNullException.ThrowIfNull(define);
        TFields result = default!;
        var schema = Define<T>(id, builder => result = define(builder));
        fields = result;
        return schema;
    }
}

public sealed partial class StructureSchema<T>
{
    /// <summary>ルートに項目を追加し、コールバックが返した項目や項目の組を受け取ります。</summary>
    public StructureSchema<T> Extend<TFields>(Func<StructureBuilder<T>, TFields> define, out TFields fields)
    {
        ArgumentNullException.ThrowIfNull(define);
        TFields result = default!;
        var extended = Extend(builder => result = define(builder));
        fields = result;
        return extended;
    }

    /// <summary>繰り返しに項目を追加し、各要素で選択する項目や項目の組を受け取ります。</summary>
    public StructureSchema<T> Extend<TElement, TFields>(StructureRepeat<T, TElement> repeat, string additionId,
        Func<StructureBuilder<TElement>, TFields> define, out TFields fields)
    {
        ArgumentNullException.ThrowIfNull(define);
        TFields result = default!;
        var extended = Extend(repeat, additionId, builder => result = define(builder));
        fields = result;
        return extended;
    }
}
