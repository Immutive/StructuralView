using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;

namespace Immutive.StructuralView.Engine;

// Bind only typed delegates to the existing collection engine. No domain
// enumeration or getter execution occurs while constructing this plan.
internal sealed class ReflectionCollectionPlan<TCollection>(
    Type declaredType, Func<PathSegment,StructureNode> nullNode,
    Func<TCollection,TraversalState,PathSegment,StructureNode> inspectValue,Func<CatalogShape> catalog,
    ReflectionPlan item, Type? keyType = null)
    : ReflectionPlan
{
    private readonly bool trackReference=!declaredType.IsValueType;
    internal override ImmutableArray<Type> DisplayEnums { get; } =
        keyType is { IsEnum: true } && !item.DisplayEnums.Contains(keyType)
            ? item.DisplayEnums.Insert(0, keyType) : item.DisplayEnums;
    internal override CatalogShape DescribeCatalog()=>catalog();

    internal override StructureNode InspectNode(object? value, TraversalState state, PathSegment segment)
    {
        if (value is null) return nullNode(segment);
        return inspectValue((TCollection)value, state.Enter(value, trackReference), segment);
    }



}

internal sealed class ReflectionFlagsPlan<T> : ReflectionPlan where T:struct,Enum
{
    internal override ImmutableArray<Type> DisplayEnums { get; } = [typeof(T)];
    private readonly Func<object?,CultureInfo,string?>? formatter=ReflectionPresentation.EnumFormatter(typeof(T));
    internal override CatalogShape DescribeCatalog()=>FlagBits<T>.Describe();
    internal override StructureNode InspectNode(object? value,TraversalState state,PathSegment segment)
        => InspectionRuntime.InspectFlags(FlagBits<T>.Read((T)value!),FlagBits<T>.FromBits,formatter,segment);

}

internal sealed partial class ReflectionPlanBuilder
{
    private ReflectionPlan BindCollection(ReflectionTypeSchema schema,Func<PathSegment,StructureNode> nullNode,
        Type? owner,MemberInfo? member)
    {
        var type=schema.DeclaredType;
        var args=schema.Arguments.ToArray();
        switch(schema.Shape)
        {
            case SchemaShape.Flags:
                return (ReflectionPlan)Create(nameof(FlagsPlan),[type]);
            case SchemaShape.Rectangular:
                return (ReflectionPlan)Create(nameof(RectangularPlan),args,type,nullNode,
                    Build(args[0],owner,member,element:true));
            case SchemaShape.Sequence:
            {
                var element=args[0];
                var rule=Rule(element,owner,member,OptionAxis.Identity);
                var itemPlan=Build(element,owner,member,element:true);
                if(rule is not null)
                    return (ReflectionPlan)Create(nameof(ConfiguredSequencePlan),[element],
                        type,nullNode,itemPlan,rule);
                if (AttributeKey(element) is { } key)
                    return (ReflectionPlan)Create(nameof(AttributeKeyedPlan), [element, key.ValueType],
                        type, nullNode, itemPlan, key.Member);
                return (ReflectionPlan)Create(nameof(SequencePlan),args,type,nullNode,itemPlan);
            }
            case SchemaShape.Map:
                return (ReflectionPlan)Create(nameof(MapPlan),args,type,nullNode,Build(args[1],owner,member,element:true));
            case SchemaShape.Set:
                return (ReflectionPlan)Create(nameof(SetPlan),args,type,nullNode,Build(args[0],owner,member,element:true));
            default:
                throw new NotSupportedException($"Unsupported collection shape: {schema.Shape}.");
        }
    }

    private static SchemaMember? AttributeKey(Type element)
    {
        var keys = ReflectionDescriptor.Get(element).Members
            .Where(x => x.Member.IsDefined(typeof(global::Immutive.StructuralView.StructureSchemaKeyAttribute), false)).ToArray();
        return keys.Length switch
        {
            0 => null,
            1 => keys[0],
            _ => throw new NotSupportedException("Multiple attribute key components are not implemented yet.")
        };
    }

    private static ReflectionPlan FlagsPlan<T>() where T:struct,Enum => new ReflectionFlagsPlan<T>();

    private static ReflectionPlan RectangularPlan<T>(Type type,Func<PathSegment,StructureNode> nullNode,ReflectionPlan item)
        => new ReflectionCollectionPlan<Array>(type,nullNode,
            (array,state,segment) => RectangularArray.InspectStructure<T>(type,array,segment,
                ((item is DeferredReflectionPlan deferred ? deferred.Target : item) as ReflectionScalarPlan<T>)?.Scalar,
                (value,key) => item.InspectNode(value,state,key)),
            () => RectangularArray.Describe(type,item.DescribeCatalog), item);

    private static ReflectionPlan SequencePlan<T>(Type type,Func<PathSegment,StructureNode> nullNode,ReflectionPlan item)
    {
        var elementPlan=new Lazy<ElementPlan<T>?>(()=>item.CreateElementPlan<T>());
        var scalarPlan=new Lazy<ReflectionScalarPlan<T>?>(()=>
            (item is DeferredReflectionPlan deferred ? deferred.Target : item) as ReflectionScalarPlan<T>);
        return new ReflectionCollectionPlan<IReadOnlyCollection<T>>(type,nullNode,
            (v,s,segment)=>
            {
                if(s.Deferred && TypedElements<T>.TryCreate(elementPlan.Value,v,s,segment,type) is {} optimized)
                    return optimized;
                return InspectionRuntime.InspectSequence(BclCollectionPolicies.Instance,v,segment,type,
                    (x,p)=>item.InspectNode(x,s,p),scalarPlan.Value?.Scalar,s.Deferred);
            },()=>new(type,CatalogKind.Sequence,Element:item.DescribeCatalog,
                Rows: source => CatalogRows.Sequence((IReadOnlyCollection<T>)source)), item);
    }

    private sealed class ReflectionKeyAccessors<T> : IKeyAccessorSource<T>
    {
        public Func<object?,CultureInfo,string?>? GetKeyFormatter(MemberInfo member)
            => ReflectionPresentation.EnumFormatter(member is PropertyInfo p?p.PropertyType:((FieldInfo)member).FieldType);

        public Func<T,TValue> Get<TValue>(MemberInfo member)
        {
            // A selector must identify the effective declared member, not a
            // hidden base slot or a member outside the selected schema.
            if(!ReflectionDescriptor.Get(typeof(T)).Members.Any(m=>RuleAddress.SameMember(m.Member,member)&&m.ValueType==typeof(TValue)))
                throw new ArgumentException("Key selector does not identify an effective declared member.");
            return ReflectionAccessors.CreateTyped<T,TValue>(member);
        }
    }

    private sealed class ReflectionKeyPlanFactory<T>(Type type,Func<PathSegment,StructureNode> nullNode,ReflectionPlan item)
        : IKeyPlanFactory<T,ReflectionPlan>
    {
        public ReflectionPlan Positional()=>SequencePlan<T>(type,nullNode,item);
        public ReflectionPlan Keyed<K>(Func<T,K> key,IEqualityComparer<K> comparer,string? policyId,
            Func<object?,CultureInfo,string?>? standardFormatter,MemberInfo? directMember=null) where K:notnull
            {
                var standard=standardFormatter;
                var elementPlan=new Lazy<ElementPlan<T>?>(()=>item.CreateElementPlan<T>());
                return new ReflectionCollectionPlan<IEnumerable<T>>(type,nullNode,
                (v,s,segment)=>
                {
                    if(s.Deferred && TypedElements<T>.TryCreateKeyed(elementPlan.Value,v,s,segment,type,key,comparer,policyId,
                        standard,null,item.ExplicitScalarPolicy,directMember) is {} optimized) return optimized;
                    return InspectionRuntime.InspectConfiguredKeyedSequence(BclCollectionPolicies.Instance,v,segment,type,key,comparer,policyId,
                        (x,q)=>item.InspectNode(x,s,q),standard,null,item.ExplicitScalarPolicy,s.Deferred);
                },()=>new(type,CatalogKind.KeyedSequence,KeyType:typeof(K),Element:item.DescribeCatalog,KeyPolicyId:policyId,
                    Rows: source => CatalogRows.Keyed((IEnumerable<T>)source, key, comparer, policyId)),
                item, standard is null ? null : typeof(K));
            }
    }

    private static ReflectionPlan ConfiguredSequencePlan<T>(Type type,Func<PathSegment,StructureNode> nullNode,
        ReflectionPlan item,object rule)
        => rule is IKeyRule<T> typed
            ? typed.Bind(new ReflectionKeyAccessors<T>(),new ReflectionKeyPlanFactory<T>(type,nullNode,item))
            : throw new InvalidOperationException("Sequence identity rule has an incompatible element domain.");

    private static ReflectionPlan AttributeKeyedPlan<T,K>(Type type,Func<PathSegment,StructureNode> nullNode,
        ReflectionPlan item,MemberInfo member) where K:notnull
        => KeyRules.Single<T,K>(member,null,null)
            .Bind(new ReflectionKeyAccessors<T>(),new ReflectionKeyPlanFactory<T>(type,nullNode,item));

    private static ReflectionPlan MapPlan<K,V>(Type type,Func<PathSegment,StructureNode> nullNode,ReflectionPlan item) where K:notnull
    {
        var standard=ReflectionPresentation.EnumFormatter(typeof(K));
        return new ReflectionCollectionPlan<IReadOnlyDictionary<K,V>>(type,nullNode,
            (v,s,segment)=>InspectionRuntime.InspectMap(BclCollectionPolicies.Instance,v,segment,type,(x,q)=>item.InspectNode(x,s,q),
                item.UsesNativeScalarEquality,item.ExplicitScalarPolicy,standard,null,s.Deferred),
            ()=>new(type,CatalogKind.Map,KeyType:typeof(K),Element:item.DescribeCatalog,
                Rows: source => CatalogRows.Map((IReadOnlyDictionary<K,V>)source)), item, typeof(K));
    }

    private static ReflectionPlan SetPlan<T>(Type type,Func<PathSegment,StructureNode> nullNode,ReflectionPlan item)
    {
        var standard=ReflectionPresentation.EnumFormatter(typeof(T));
        return new ReflectionCollectionPlan<IReadOnlySet<T>>(type,nullNode,
            (v,s,segment)=>InspectionRuntime.InspectSet(BclCollectionPolicies.Instance,v,segment,type,(x,q)=>item.InspectNode(x,s,q),
                item.ExplicitScalarPolicy,standard,null,s.Deferred),
            ()=>new(type,CatalogKind.Set,KeyType:typeof(T),Element:item.DescribeCatalog,
                Rows: source => CatalogRows.Set((IReadOnlySet<T>)source)), item, typeof(T));
    }

}
