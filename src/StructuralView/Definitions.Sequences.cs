using System.Globalization;
using Immutive.StructuralView.Engine.Generated;

namespace Immutive.StructuralView;

public sealed partial class StructureBuilder<T>
{
    /// <summary>配列やリストの各要素を単一値として登録し、元の位置で照合します。</summary>
    /// <typeparam name="TCollection">配列や IReadOnlyList を実装するコレクションの宣言型。</typeparam>
    /// <typeparam name="TElement">一つの値として比較する要素の宣言型。</typeparam>
    /// <param name="id">同じ親の下で一意の項目 ID。</param>
    /// <param name="read">必要になったときにコレクションを取得する関数。</param>
    /// <param name="label">UI カルチャに応じて項目名を返す関数。</param>
    /// <param name="order">表示順。小さい値を先に表示します。</param>
    /// <param name="valueLabel">値と UI カルチャから要素の表示名を返す関数。</param>
    /// <remarks>要素は直接値を持ちます。ByIndex は 0 から始まる元の位置を指定します。</remarks>
    public StructureRepeat<T, TElement> RepeatValues<TCollection, TElement>(string id, Func<T, TCollection> read,
        Func<CultureInfo, string?>? label = null, int? order = null,
        Func<TElement, CultureInfo, string?>? valueLabel = null) where TCollection : IReadOnlyList<TElement>?
    {
        var scalar = GeneratedSchema<TElement>.ConfiguredScalar(null, null, null, valueLabel);
        builder.RepeatValues(context.NewMember(id), read, scalar, label, order);
        return RegisterValues<TCollection, TElement>(id, scalar);
    }

    /// <summary>辞書の各値を単一値として登録し、辞書のキーで照合します。</summary>
    /// <remarks>keyLabel はキーの表示、valueLabel は値の表示にだけ使います。照合には入力の辞書の比較器を使います。</remarks>
    public StructureRepeat<T, TValue> DictionaryValues<TCollection, TKey, TValue>(string id, Func<T, TCollection> read,
        Func<CultureInfo, string?>? label = null, int? order = null,
        Func<TValue, CultureInfo, string?>? valueLabel = null, Func<TKey, CultureInfo, string?>? keyLabel = null)
        where TCollection : IReadOnlyDictionary<TKey, TValue>? where TKey : notnull
    {
        var scalar = GeneratedSchema<TValue>.ConfiguredScalar(null, null, null, valueLabel);
        builder.Map<TCollection, TKey, TValue>(context.NewMember(id), read, scalar, label, order, keyLabel);
        return RegisterValues<TCollection, TValue>(id, scalar);
    }

    /// <summary>辞書の値に子のスキーマを適用します。子の項目は ByKey や All で商品などを選んだ後に指定します。</summary>
    /// <remarks>照合には入力の辞書のキーと比較器を使います。値の型に定義された一覧用のキーは使いません。</remarks>
    public StructureRepeat<T, TValue> Dictionary<TCollection, TKey, TValue>(string id, Func<T, TCollection> read,
        StructureSchema<TValue> element, Func<CultureInfo, string?>? label = null, int? order = null,
        Func<TKey, CultureInfo, string?>? keyLabel = null)
        where TCollection : IReadOnlyDictionary<TKey, TValue>? where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(element);
        builder.Map<TCollection, TKey, TValue>(context.NewMember(id), read, element.ReusableSchema().Definition,
            label, order, keyLabel);
        return RegisterRepeat<TCollection, TValue>(id, element);
    }

    /// <summary>集合の各要素を単一値として登録します。</summary>
    /// <remarks>集合の比較器で要素を対応付けてから、実際の値を比較します。列挙順の違いは変更に含めません。</remarks>
    public StructureRepeat<T, TElement> SetValues<TCollection, TElement>(string id, Func<T, TCollection> read,
        Func<CultureInfo, string?>? label = null, int? order = null,
        Func<TElement, CultureInfo, string?>? valueLabel = null) where TCollection : IReadOnlySet<TElement>?
    {
        var scalar = GeneratedSchema<TElement>.ConfiguredScalar(null, null, null, valueLabel);
        builder.Set(context.NewMember(id), read, scalar, label, order);
        return RegisterValues<TCollection, TElement>(id, scalar);
    }

    private StructureRepeat<T, TElement> RegisterValues<TCollection, TElement>(string id, GeneratedSchema<TElement> scalar)
    {
        var element = StructureSchema<TElement>.FromCatalog(scalar.CreateFieldCatalog(new(id)), new(new object()));
        return RegisterRepeat<TCollection, TElement>(id, element);
    }

    private StructureRepeat<T, TElement> RegisterRepeat<TCollection, TElement>(string id, StructureSchema<TElement> element)
    {
        context.Register(id, typeof(TCollection), element, element.Context, repeated: true);
        return new(HandleContext, HandlePath(id), [], element);
    }
}
