using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

public sealed partial class StructureView<T>
{
    /// <summary>位置で照合している一覧のキーに、要素の単一値を使います。</summary>
    /// <remarks>キーの取得結果は同じ項目を読むときにも使います。比較規則のIDはアプリが管理します。</remarks>
    public StructureView<T> WithKey<TElement, TKey>(StructureRepeat<T, TElement> repeat,
        StructureField<TElement, TKey> field, IEqualityComparer<TKey>? comparer = null,
        string? policyId = null) where TKey : notnull
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(repeat);
        ArgumentNullException.ThrowIfNull(field);
        var element = repeat.Element;
        field.Validate(element.Context);
        if (field.Path.Steps is not [string id])
            throw new ArgumentException("Use a scalar directly on the repeated element.", nameof(field));
        return WithKey(repeat, element.ReusableSchema().Getter<TKey>(id), comparer, policyId);
    }

    /// <summary>位置で照合している一覧のキーに、要素から計算した値を使います。</summary>
    /// <remarks>計算式が参照する項目と、項目の値取得が同じ処理であるかは推定しません。</remarks>
    public StructureView<T> WithKey<TElement, TKey>(StructureRepeat<T, TElement> repeat,
        Func<TElement, TKey> key, IEqualityComparer<TKey>? comparer = null,
        string? policyId = null) where TKey : notnull
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(repeat);
        ArgumentNullException.ThrowIfNull(key);
        var scope = repeat.Validate(context);
        if (scope.Repetition?.Kind != E.GroupKind.Sequence || repeat.Path.Steps.Length != 1)
            throw new ArgumentException("Use a positional sequence directly on this view.", nameof(repeat));
        var element = context.ChildView(repeat.Path, () => repeat.Element);
        var updated = ReusableSchema().WithKey(scope, element.ReusableSchema(), key, comparer, policyId);
        return FromSchema(Id, updated, new(context.Family, source: context));
    }

    /// <summary>既存の一覧を、変換後のビューの照合方法で指定します。</summary>
    public StructureRepeat<T, TElement> Repeat<TElement>(StructureRepeat<T, TElement> repeat)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(repeat);
        repeat.Validate(context);
        if (repeat.Path.Steps.Length != 1)
            throw new ArgumentException("Use a repeat directly on this view.", nameof(repeat));
        return new(context, repeat.Path, [], context.ChildView(repeat.Path, () => repeat.Element));
    }
}
