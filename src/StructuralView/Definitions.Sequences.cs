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
        var element = StructureSchema<TElement>.FromCatalog(scalar.CreateFieldCatalog(new(id)), new(new object()));
        context.Register(id, typeof(TCollection), element, element.Context, repeated: true);
        return new(HandleContext, HandlePath(id), [], element);
    }
}
