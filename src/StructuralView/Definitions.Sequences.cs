using System.Globalization;
using Immutive.StructuralView.Engine.Generated;

namespace Immutive.StructuralView;

public sealed partial class StructureBuilder<T>
{
    /// <summary>要素そのものが単一値である列を元の位置で照合します。</summary>
    /// <remarks>列と要素の宣言型を保持します。要素に追加の子項目は作りません。</remarks>
    public StructureRepeat<T, TElement> RepeatValues<TCollection, TElement>(string id, Func<T, TCollection> read,
        Func<CultureInfo, string?>? label = null, int? order = null,
        Func<TElement, CultureInfo, string?>? valueLabel = null) where TCollection : IReadOnlyList<TElement>?
    {
        var scalar = GeneratedSchema<TElement>.ConfiguredScalar(null, null, null, valueLabel);
        builder.RepeatValues(new(id), read, scalar, label, order);
        var element = StructureView<TElement>.FromCatalog(scalar.CreateFieldCatalog(new(id)), new(new object()));
        context.Register(id, typeof(TCollection), element, element.Context, repeated: true);
        return new(HandleContext, HandlePath(id), [], element);
    }
}
