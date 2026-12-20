using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace Immutive.StructuralView.Engine.Generated;

/// <summary>生成コード専用の型付きスキーマFactory。直接利用は想定しません。</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
internal static class GeneratedSchemaFactory
{
    // Bind collection types only at Repeat call sites. An instance member on
    // FieldSchema<T> makes Native AOT expand T -> IReadOnlyList<T> recursively.
    internal static GeneratedSchema<IReadOnlyList<TSource>?> AsSequence<TSource>(this FieldSchema<TSource> schema) =>
        Sequence<IReadOnlyList<TSource>?, TSource>(x => x!, () => schema.Definition);

    internal static GeneratedSchema<IReadOnlyList<TSource>?> AsKeyedSequence<TSource, TKey>(
        this FieldSchema<TSource> schema, Func<TSource, TKey> key,
        IEqualityComparer<TKey>? comparer, string? policyId, Func<TKey, CultureInfo, string?>? keyLabel = null) where TKey : notnull
        => schema.AsKeyedCollection<IReadOnlyList<TSource>?, TSource, TKey>(key, comparer, policyId, keyLabel);

    internal static GeneratedSchema<TCollection> AsKeyedCollection<TCollection, TSource, TKey>(
        this FieldSchema<TSource> schema, Func<TSource, TKey> key, IEqualityComparer<TKey>? comparer, string? policyId,
        Func<TKey, CultureInfo, string?>? keyLabel = null)
        where TCollection : IReadOnlyCollection<TSource>? where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(key);
        _ = InspectionIdentity.CreateTyped(comparer, policyId);
        return KeyedCore<TCollection, TSource, TKey>(
            x => x!, () => schema.Definition, key, comparer ?? EqualityComparer<TKey>.Default, policyId,
            keyLabel is null ? schema.KeyLabel(key) : (value, culture) => keyLabel((TKey)value!, culture));
    }

    private static GeneratedPlan<C> Collection<C>(
        Func<C,TraversalState,PathSegment,StructureNode> inspectValue,Func<CatalogShape> catalog)
    {
        bool track=!typeof(C).IsValueType;
        StructureNode InspectNode(C value, TraversalState state, PathSegment segment)
        {
            if (value is null) return StructureNode.Scalar.Create(segment, value);
            return inspectValue(value, state.Enter(value, track), segment);
        }
        return new(InspectNode,Catalog:catalog);
    }

    internal static GeneratedSchema<T> Flags<T>(Func<T, CultureInfo, string?>? valueLabel) where T : struct, Enum
    {
        Func<object?, CultureInfo, string?>? formatter = valueLabel is null ? null :
            (value, culture) => valueLabel((T)value!, culture);
        return GeneratedSchema<T>.FromBinder((_, _) => new(
            (value, _, segment) => InspectionRuntime.InspectFlags(FlagBits<T>.Read(value), FlagBits<T>.FromBits,
                formatter, segment), Catalog: FlagBits<T>.Describe));
    }

    /// <summary>生成専用。Nullableの構造スキーマを作成します。</summary>
    /// <typeparam name="T">値型。</typeparam>
    /// <param name="schema">非null値のスキーマ。</param>
    public static GeneratedSchema<T?> Nullable<T>(Func<GeneratedSchema<T>> schema) where T:struct
        => GeneratedSchema<T?>.FromBinder((context,address)=>
        {
            var plan=schema().Bind(context,default);
            StructureNode InspectNode(T? v, TraversalState state, PathSegment segment)
                => v.HasValue
                    ? InspectionIdentity.LiftNullable(plan.InspectNode(v.Value, state, segment), InspectionEquality<T?>.Default)
                    : StructureNode.Scalar.Create(segment, v);
            return new(InspectNode,Catalog:()=>plan.DescribeCatalog() with { Type=typeof(T?) });
        }, (Func<FieldSchema<T>, GeneratedSchema<T?>>)(child => Nullable(() => child.Definition)));

    private sealed class SequenceFactory<C,T>(Func<C,IReadOnlyCollection<T>> convert,GeneratedPlan<T> item,
        Type? declaredKeyType,Func<object?,CultureInfo,string?>? declaredKeyFormatter)
        : IKeyPlanFactory<T,GeneratedPlan<C>>
    {
        public GeneratedPlan<C> Positional()=>Collection<C>(
            (v,s,segment)=>
            {
                var values=convert(v);
                if (s.Deferred && TypedElements<T>.TryCreate(item.GetElementPlan?.Invoke(),values,s,segment,typeof(C)) is {} optimized)
                    return optimized;
                return InspectionRuntime.InspectSequence(BclCollectionPolicies.Instance,values,segment,typeof(C),
                    (x,p)=>item.InspectNode(x,s,p),item.Scalar,s.Deferred);
            },()=>new(typeof(C),CatalogKind.Sequence,Element:item.DescribeCatalog,
                Rows: source => CatalogRows.Sequence(convert((C)source))));
        public GeneratedPlan<C> Keyed<K>(Func<T,K> key,IEqualityComparer<K> comparer,string? policyId,
            Func<object?,CultureInfo,string?>? standardFormatter,MemberInfo? directMember=null) where K:notnull
        {
            if(declaredKeyFormatter is not null&&declaredKeyType!=typeof(K))
                throw new InvalidOperationException("Collection key formatter requires the exact configured key domain.");
            return KeyedFormatted(key,comparer,policyId,standardFormatter,declaredKeyFormatter,directMember);
        }
        internal GeneratedPlan<C> KeyedFormatted<K>(Func<T,K> key,IEqualityComparer<K> comparer,string? policyId,
            Func<object?,CultureInfo,string?>? keyFormatter,Func<object?,CultureInfo,string?>? customKeyFormatter,
            MemberInfo? directMember=null,Func<T,K>? declaredGetter=null) where K:notnull
            =>Collection<C>(
                (v,s,segment)=>
                {
                    var values=convert(v);
                    if(s.Deferred && TypedElements<T>.TryCreateKeyed(item.GetElementPlan?.Invoke(),values,s,segment,typeof(C),key,
                        comparer,policyId,keyFormatter,customKeyFormatter,item.ExplicitScalarPolicy,directMember,declaredGetter) is {} optimized) return optimized;
                    return InspectionRuntime.InspectConfiguredKeyedSequence(BclCollectionPolicies.Instance,values,segment,typeof(C),key,comparer,policyId,
                        (x,q)=>item.InspectNode(x,s,q),keyFormatter,customKeyFormatter,item.ExplicitScalarPolicy,s.Deferred);
                },()=>new(typeof(C),CatalogKind.KeyedSequence,KeyType:typeof(K),Element:item.DescribeCatalog,KeyPolicyId:policyId,
                    Rows: source => CatalogRows.Keyed(convert((C)source), key, comparer, policyId)));
    }

    /// <summary>生成専用。各軸の下限と長さを保ち、座標で要素を照合する多次元配列のスキーマを作成します。</summary>
    /// <typeparam name="C">多次元配列の宣言型。</typeparam>
    /// <typeparam name="T">要素の宣言型。</typeparam>
    /// <param name="schema">要素スキーマ。</param>
    public static GeneratedSchema<C> Rectangular<C,T>(Func<GeneratedSchema<T>> schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (!typeof(C).IsArray || typeof(C).GetArrayRank() is < 2 or > 32 || typeof(C).GetElementType() != typeof(T))
            throw new ArgumentException("Expected a rectangular array of the declared element type.",nameof(schema));
        return GeneratedSchema<C>.FromBinder((context,_) =>
        {
            var item = schema().Bind(context,default);
            return Collection<C>(
                (array,state,segment) => RectangularArray.InspectStructure<T>(typeof(C),(Array)(object)array!,segment,item.Scalar,
                    (value,key) => item.InspectNode((T)value!,state,key)),
                () => RectangularArray.Describe(typeof(C),item.DescribeCatalog));
        });
    }

    /// <summary>生成専用。位置照合のシーケンススキーマを作成します。</summary>
    /// <typeparam name="C">コレクションの宣言型。</typeparam>
    /// <typeparam name="T">要素の宣言型。</typeparam>
    /// <param name="convert">読み取り専用コレクションへの変換。</param>
    /// <param name="schema">要素スキーマ。</param>
    public static GeneratedSchema<C> Sequence<C,T>(Func<C,IReadOnlyCollection<T>> convert,
        Func<GeneratedSchema<T>> schema)
        => SequenceCore(convert,schema,static factory=>factory.Positional());

    /// <summary>生成専用。キー照合のシーケンススキーマを作成します。</summary>
    /// <typeparam name="C">コレクションの宣言型。</typeparam>
    /// <typeparam name="T">要素の宣言型。</typeparam>
    /// <typeparam name="K">非nullのキー型。</typeparam>
    /// <param name="convert">読み取り専用コレクションへの変換。</param>
    /// <param name="schema">要素スキーマ。</param>
    /// <param name="key">安定した一意キーの取得関数。</param>
    /// <param name="keyFormatter">型固有のキー表示書式。</param>
    /// <param name="customKeyFormatter">属性由来のキー表示書式。</param>
    public static GeneratedSchema<C> KeyedSequence<C,T,K>(Func<C,IReadOnlyCollection<T>> convert,
        Func<GeneratedSchema<T>> schema,Func<T,K> key,
        Func<object?,CultureInfo,string?>? keyFormatter=null,
        Func<object?,CultureInfo,string?>? customKeyFormatter=null) where K:notnull
        => KeyedCore(convert, schema, key, EqualityComparer<K>.Default, null, keyFormatter, customKeyFormatter);

    internal static GeneratedSchema<C> KeyedCore<C,T,K>(Func<C,IReadOnlyCollection<T>> convert,
        Func<GeneratedSchema<T>> schema, Func<T,K> key, IEqualityComparer<K> comparer, string? policyId,
        Func<object?,CultureInfo,string?>? keyFormatter=null,
        Func<object?,CultureInfo,string?>? customKeyFormatter=null) where K:notnull
        =>SequenceCore(convert,schema,factory=>factory.KeyedFormatted(v=>
        {
            if(v is null)throw new ArgumentException("A keyed sequence element cannot be null.");
            return key(v);
        },comparer,policyId,keyFormatter,customKeyFormatter,declaredGetter:key),typeof(K),customKeyFormatter);

    private static GeneratedSchema<C> SequenceCore<C,T>(Func<C,IReadOnlyCollection<T>> convert,
        Func<GeneratedSchema<T>> schema,Func<SequenceFactory<C,T>,GeneratedPlan<C>> defaultPlan,
        Type? declaredKeyType=null,Func<object?,CultureInfo,string?>? declaredKeyFormatter=null)
        =>GeneratedSchema<C>.FromBinder((context,address)=>
        {
            var descriptor=schema();
            var item=descriptor.Bind(context,default);
            var factory=new SequenceFactory<C,T>(convert,item,declaredKeyType,declaredKeyFormatter);
            var rule=context.Rule(typeof(T),address,OptionAxis.Identity);
            return rule is null?defaultPlan(factory):
                rule is IKeyRule<T> typed?typed.Bind(descriptor.KeyAccessors(),factory):
                throw new InvalidOperationException("Sequence identity rule has an incompatible element domain.");
        }, (FieldSchema<T> element) => SequenceCore(convert, () => element.Definition, defaultPlan,
            declaredKeyType, declaredKeyFormatter));

    /// <summary>生成専用。辞書のスキーマを構築します。</summary>
    /// <typeparam name="C">辞書の宣言型。</typeparam>
    /// <typeparam name="K">非nullのキー型。</typeparam>
    /// <typeparam name="V">値の宣言型。</typeparam>
    /// <param name="convert">読み取り専用辞書への変換。</param>
    /// <param name="schema">値スキーマ。</param>
    /// <param name="formatter">型固有のキー表示書式。</param>
    /// <param name="customFormatter">属性由来のキー表示書式。</param>
    public static GeneratedSchema<C> Map<C,K,V>(Func<C,IReadOnlyDictionary<K,V>> convert,
        Func<GeneratedSchema<V>> schema,Func<object?,CultureInfo,string?>? formatter,
        Func<object?,CultureInfo,string?>? customFormatter) where K:notnull
        =>GeneratedSchema<C>.FromBinder((context,address)=>
        {
            var item=schema().Bind(context,default);
            return Collection<C>(
                (v,s,segment)=>InspectionRuntime.InspectMap(BclCollectionPolicies.Instance,convert(v),segment,typeof(C),(x,q)=>item.InspectNode(x,s,q),
                    item.UsesNativeScalarEquality,item.ExplicitScalarPolicy,formatter,customFormatter,s.Deferred),
                ()=>new(typeof(C),CatalogKind.Map,KeyType:typeof(K),Element:item.DescribeCatalog,
                    Rows: source => CatalogRows.Map(convert((C)source))));
        }, (FieldSchema<V> element) => Map(convert, () => element.Definition, formatter, customFormatter));

    /// <summary>生成専用。集合のスキーマを構築します。</summary>
    /// <typeparam name="C">集合の宣言型。</typeparam>
    /// <typeparam name="T">要素の宣言型。</typeparam>
    /// <param name="convert">読み取り専用集合への変換。</param>
    /// <param name="schema">要素スキーマ。</param>
    /// <param name="formatter">型固有の表示書式。</param>
    /// <param name="customFormatter">属性由来の表示書式。</param>
    public static GeneratedSchema<C> Set<C,T>(Func<C,IReadOnlySet<T>> convert,
        Func<GeneratedSchema<T>> schema,Func<object?,CultureInfo,string?>? formatter,
        Func<object?,CultureInfo,string?>? customFormatter)
        =>GeneratedSchema<C>.FromBinder((context,address)=>
        {
            var item=schema().Bind(context,default);
            return Collection<C>(
                (v,s,segment)=>InspectionRuntime.InspectSet(BclCollectionPolicies.Instance,convert(v),segment,typeof(C),(x,q)=>item.InspectNode(x,s,q),
                    item.ExplicitScalarPolicy,formatter,customFormatter,s.Deferred),
                ()=>new(typeof(C),CatalogKind.Set,KeyType:typeof(T),Element:item.DescribeCatalog,
                    Rows: source => CatalogRows.Set(convert((C)source))));
        });

}
