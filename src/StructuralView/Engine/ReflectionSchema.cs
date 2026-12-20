using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Immutive.StructuralView.Engine;

/// <summary>Explicit declared-type reflection backend. It does not use generated inspection
/// or implicitly expand runtime subtypes. Native AOT and trimming are outside its guarantees.</summary>
internal static class ReflectionSchema
{
    /// <summary>宣言型の元スナップショットをReflectionで取得します。</summary>
    /// <typeparam name="T">対象の宣言型。</typeparam>
    /// <param name="value">対象値。</param>
    /// <param name="options">比較設定。nullは既定。</param>
    [RequiresUnreferencedCode("Reflection inspection requires public members and attribute metadata.")]
    [RequiresDynamicCode("Reflection inspection constructs closed generic execution plans at runtime.")]
    public static StructureNode InspectStructure<T>(T value, StructureConfiguration? options = null)
        => GetPlan<T>(options ?? StructureConfiguration.Empty)
            .InspectNode(value, TraversalState.Root, PathSegment.Root.Instance);

    /// <summary>宣言型Tの左右の構造と差分を取得します。</summary>
    /// <typeparam name="T">対象の宣言型。</typeparam>
    /// <param name="before">変更前。</param>
    /// <param name="after">変更後。</param>
    /// <param name="options">比較設定。nullは既定。</param>
    [RequiresUnreferencedCode("Reflection inspection requires public members and attribute metadata.")]
    [RequiresDynamicCode("Reflection inspection constructs closed generic execution plans at runtime.")]
    public static Comparison CompareStructure<T>(T before, T after, StructureConfiguration? options = null)
    {
        var plan = GetPlan<T>(options ?? StructureConfiguration.Empty);
        return new(() => plan.InspectNode(before, TraversalState.Root, PathSegment.Root.Instance),
            () => plan.InspectNode(after, TraversalState.Root, PathSegment.Root.Instance),
            !typeof(T).IsValueType && ReferenceEquals(before, after));
    }

    /// <summary>オブジェクト型の公開メンバーを調べ、入力を読まずに再利用可能な項目定義を取得します。</summary>
    /// <typeparam name="T">メンバーを持つクラス、構造体またはインターフェイス。</typeparam>
    /// <exception cref="NotSupportedException">単一値、コレクションなど、オブジェクトの定義を持たない型です。</exception>
    [RequiresUnreferencedCode("Reflection inspection requires public members and attribute metadata.")]
    [RequiresDynamicCode("Reflection inspection constructs closed generic execution plans at runtime.")]
    public static FieldSchema<T> CreateFieldSchema<T>(StructureConfiguration? rules = null)
    {
        if (GetPlan<T>(rules ?? StructureConfiguration.Empty).DescribeCatalog().Kind != CatalogKind.Object)
            throw new NotSupportedException("Only object definitions can be reused as groups or extended.");
        return rules is null || rules.Rules.Count == 0
            ? ReflectionPlanBuilder.ObjectDefinition<T>.Schema.Value
            : ReflectionPlanBuilder.ObjectDefinition<T>.Create(rules);
    }

    /// <summary>入力値を読まずに宣言型の実効カタログを構築します。</summary>
    /// <typeparam name="T">入力ルートの宣言型。</typeparam>
    [RequiresUnreferencedCode("Reflection inspection requires public members and attribute metadata.")]
    [RequiresDynamicCode("Reflection inspection constructs closed generic execution plans at runtime.")]
    public static FieldCatalog<T> CreateFieldCatalog<T>(CatalogId id, StructureConfiguration? options = null)
        => FieldCatalog<T>.BindRoot(additions => new(id, metadata => CreateCatalogPlan<T>(options, metadata, additions)));

    internal static CatalogPlan<T> CreateCatalogPlan<T>(StructureConfiguration? options, CatalogMetadata metadata,
        CatalogAddition[]? additions=null)
    {
        var plan = additions is not null
            ? new ReflectionPlanBuilder(options ?? StructureConfiguration.Empty, additions).Build(typeof(T))
            : GetPlan<T>(options ?? StructureConfiguration.Empty);
        var catalog = new CatalogPlan<T>(plan.DescribeCatalog(),
            value => plan.InspectNode(value, TraversalState.Root, PathSegment.Root.Instance), metadata);
        if (!plan.DisplayEnums.IsEmpty)
            metadata.Graph!.RootDisplay = ReflectionPresentation.EnumDefaults(plan.DisplayEnums);
        return catalog;
    }

    private static ReflectionPlan GetPlan<T>(StructureConfiguration options)
        => options.GetPlan(typeof(T), static (type, settings) => new ReflectionPlanBuilder(settings).Build(type));
}

// A deferred child can safely retain its parent's immutable ancestry.
// Only entering a structural node adds a frame. Scalar leaves share it.
internal class TraversalState
{
    internal const int MaxDepth = 256;
    private readonly TraversalState? parent;
    private readonly object? tracked;
    private readonly int depth;
    internal bool Deferred { get; }
    internal static TraversalState Root { get; } = new(true);
    internal TraversalState(bool deferred = false) => Deferred = deferred;

    protected TraversalState(TraversalState parent, object? tracked)
    {
        this.parent = parent;
        this.tracked = tracked;
        depth = parent.depth + 1;
        Deferred = parent.Deferred;
    }

    // An element can only reference an ancestor assignable to its declared type.
    internal bool HasAncestor<T>()
    {
        for (var frame = this; frame is not null; frame = frame.parent)
            if (frame.tracked is T) return true;
        return false;
    }

    internal bool CanDescend => depth < MaxDepth;

    internal bool CanEnter(object value, bool trackReference)
    {
        if (!CanDescend) return false;
        if (trackReference)
            for (var frame = this; frame is not null; frame = frame.parent)
                if (ReferenceEquals(value, frame.tracked)) return false;
        return true;
    }

    internal TraversalState Enter(object value, bool trackReference, bool hasViews = false)
    {
        if (!CanEnter(value, trackReference))
            throw new InvalidOperationException(depth >= MaxDepth
                ? "Inspection depth limit exceeded." : "Cycle in inspection input.");
        return hasViews ? new ViewFrame(this, trackReference ? value : null) : new(this, trackReference ? value : null);
    }
}

internal abstract class ReflectionPlan
{
    // 途中に名前付きメンバーがない一覧の各段でも、表示するキーと値の型を呼び出し元へ伝える。
    internal virtual ImmutableArray<Type> DisplayEnums => [];
    internal virtual bool UsesNativeScalarEquality => false;
    internal virtual CatalogShape DescribeCatalog()=>new(typeof(void),CatalogKind.Unsupported);
    internal virtual ElementPlan<TSource>? CreateElementPlan<TSource>() => null;
    internal virtual IInspectionEquality? ExplicitScalarPolicy => null;
    internal virtual StructureNode InspectNode(object? value, TraversalState state, PathSegment segment)
        => throw new NotSupportedException("This structure is not supported by reflection.");

}

internal sealed class DeferredReflectionPlan : ReflectionPlan
{
    internal ReflectionPlan Target { get; set; } = null!;
    internal override ImmutableArray<Type> DisplayEnums => Target?.DisplayEnums ?? [];
    internal override bool UsesNativeScalarEquality => Target.UsesNativeScalarEquality;
    internal override CatalogShape DescribeCatalog()=>Target.DescribeCatalog();
    internal override ElementPlan<TSource>? CreateElementPlan<TSource>() => Target.CreateElementPlan<TSource>();
    internal override IInspectionEquality? ExplicitScalarPolicy => Target.ExplicitScalarPolicy;
    internal override StructureNode InspectNode(object? value, TraversalState state, PathSegment segment)
        => Target.InspectNode(value, state, segment);

}

internal sealed class ReflectionScalarPlan<T>(ScalarBinding<T> binding) : ReflectionPlan
{
    private static readonly ImmutableArray<Type> EnumTypes =
        (Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T)) is { IsEnum: true } type ? [type] : [];
    internal override ImmutableArray<Type> DisplayEnums => EnumTypes;
    internal ReflectionScalarPlan(EqualityRule<T>? equality, Func<object?, CultureInfo, string?>? attributeFormatter)
        : this(new(equality, attributeFormatter, ReflectionPresentation.EnumFormatter(typeof(T)))) { }

    internal ScalarBinding<T> Scalar { get; } = binding;
    internal override bool UsesNativeScalarEquality => Scalar.UsesNativeScalarEquality;
    // Keep the resolved value rule on the scalar, including unnamed elements and scalar roots.
    internal override CatalogShape DescribeCatalog() => new(typeof(T), CatalogKind.Scalar,
        ScalarContract: Scalar.Policy.ExplicitId is { } id ? new(comparisonId: id) : null);
    internal override IInspectionEquality? ExplicitScalarPolicy => Scalar.ExplicitScalarPolicy;
    internal override StructureNode InspectNode(object? value, TraversalState state, PathSegment segment)
        => Scalar.CreateNode(value,segment);
}

internal sealed record BoundReflectionMember(PathSegment.Member Name,Func<object,object?> Read,ReflectionPlan Plan,
    MemberInfo? Member, object? ElementMember = null, bool HasView = false);

internal sealed class ReflectionObjectPlan(Type type,Func<PathSegment,StructureNode> nullNode,
    ImmutableArray<BoundReflectionMember> members) : ReflectionPlan
{
    private readonly bool trackReference=!type.IsValueType;
    private readonly bool hasViews = members.Any(m => m.HasView);
    private readonly (BoundReflectionMember Member, PathSegment.Member Segment)[] boundMembers =
        members.Select(member => (member, member.Name)).ToArray();

    private readonly MemberLayout layout = new(members.Select(member => member.Name).ToImmutableArray());

    internal override CatalogShape DescribeCatalog()=>new(type,CatalogKind.Object,
        boundMembers.Select(m=>new CatalogMember(m.Segment,m.Member.Plan.DescribeCatalog,
            Read: m.Member.Member is null ? null : m.Member.Read)).ToArray());

    internal override ElementPlan<TSource>? CreateElementPlan<TSource>()
    {
        if (typeof(TSource) != type || boundMembers.Length == 0) return null;
        var elementMembers = new ElementMember<TSource>[boundMembers.Length];
        for (int i = 0; i < elementMembers.Length; i++)
        {
            var member=boundMembers[i].Member;
            if (member.Member is null)
            {
                elementMembers[i] = (ElementMember<TSource>)member.ElementMember!;
                continue;
            }
            var valueType=member.Member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member.Member).FieldType;
            var scalar=member.Plan is DeferredReflectionPlan deferred ? deferred.Target : member.Plan;
            if (scalar.GetType()!=typeof(ReflectionScalarPlan<>).MakeGenericType(valueType))
            {
                elementMembers[i] = new(member.Name);
                continue;
            }
            var factory=typeof(ReflectionObjectPlan).GetMethod(nameof(CreateElementMember),BindingFlags.Static|BindingFlags.NonPublic)!;
            elementMembers[i] = (ElementMember<TSource>)factory.MakeGenericMethod(typeof(TSource), valueType).Invoke(null, [member, scalar])!;
        }
        return new((value, state, segment, keySlot) => InspectElement(value, state, segment, keySlot), elementMembers, layout);
    }

    private static ElementMember<TSource> CreateElementMember<TSource,TValue>(BoundReflectionMember member,ReflectionScalarPlan<TValue> plan)
    {
        var getter=ReflectionAccessors.CreateTyped<TSource,TValue>(member.Member!);
        return new(member.Name, plan.Scalar,
            elements=>new TypedMember<TSource,TValue>(getter,plan.Scalar,member.Name,elements));
    }

    internal override StructureNode InspectNode(object? value, TraversalState state, PathSegment segment)
        => InspectElement(value, state, segment, -1);

    private StructureNode InspectElement(object? value, TraversalState state, PathSegment segment, int keySlot)
    {
        if (value is null) return nullNode(segment);
        var ancestry = state.Enter(value, trackReference, hasViews);
        if (state.Deferred)
            return StructureNode.Group.DeferredObject(segment, layout,
                i => boundMembers[i].Member.Plan.InspectNode(
                    i == keySlot ? ((PathSegment.Key)segment).Value : boundMembers[i].Member.Read(value),
                    ancestry, boundMembers[i].Segment), type);

        var children = ImmutableArray.CreateBuilder<StructureNode>(boundMembers.Length);
        foreach (var entry in boundMembers)
            children.Add(entry.Member.Plan.InspectNode(entry.Member.Read(value), ancestry, entry.Segment));
        return new StructureNode.Group(segment, GroupKind.Object, children.MoveToImmutable(), declaredType: type);
    }



}

internal sealed class ReflectionNullablePlan<T>(ReflectionPlan underlying) : ReflectionPlan
{
    internal override ImmutableArray<Type> DisplayEnums => underlying.DisplayEnums;
    internal override CatalogShape DescribeCatalog()=>underlying.DescribeCatalog() with { Type=typeof(T) };
    internal override StructureNode InspectNode(object? value, TraversalState state, PathSegment segment)
        => value is null ? StructureNode.Scalar.Create(segment, default(T))
            : InspectionIdentity.LiftNullable(underlying.InspectNode(value, state, segment), InspectionEquality<T>.Default);


}

internal static class ReflectionAccessors
{
    private delegate TValue StructGetter<T,TValue>(ref T receiver);
    internal static Func<object,object?> Create<T,TValue>(MemberInfo member)
    {
        var getter=CreateTyped<T,TValue>(member);
        return receiver=>getter((T)receiver);
    }

    internal static Func<T,TValue> CreateTyped<T,TValue>(MemberInfo member)
    {
        if(member is PropertyInfo p)
        {
            try
            {
                if(typeof(T).IsValueType)
                {
                    var getter=p.GetMethod!.CreateDelegate<StructGetter<T,TValue>>();
                    return receiver=>{var copy=receiver;return getter(ref copy);};
                }
                var referenceGetter=p.GetMethod!.CreateDelegate<Func<T,TValue>>();
                return referenceGetter;
            }
            catch(ArgumentException) { }
            catch(MemberAccessException) { }
            return receiver=>
            {
                try { return (TValue)p.GetValue(receiver)!; }
                catch(TargetInvocationException ex) when(ex.InnerException is not null)
                {
                    ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                    throw;
                }
            };
        }
        var field=(FieldInfo)member;
        return receiver=>(TValue)field.GetValue(receiver)!;
    }
}

// Plan graph belongs to one operation. Recursive schemas use deferred slots;
// traversal state is never retained by a resolved plan.
internal sealed partial class ReflectionPlanBuilder(StructureConfiguration options, CatalogAddition[]? additions = null)
{
    private readonly record struct Address(Type Type,Type? Owner,MemberInfo? Member,bool Element);
    private readonly Dictionary<Address,DeferredReflectionPlan> plans=[];
    private int depth;
    private readonly Dictionary<StructureResourceKey, MemberInfo> automaticKeys = [];

    internal ReflectionPlan Build(Type type,Type? owner=null,MemberInfo? member=null,bool element=false)
    {
        var address=new Address(type,owner,member,element);
        if(plans.TryGetValue(address,out var existing))return existing;
        if(plans.Count>=4096||depth>=128)
            throw new NotSupportedException("Field schema exceeds the supported complexity.");
        var slot=new DeferredReflectionPlan();
        plans.Add(address,slot);
        depth++;
        try { slot.Target=Resolve(type,owner,member,element);return slot; }
        finally { depth--; }
    }

    private object? Rule(Type type,Type? owner,MemberInfo? member,OptionAxis axis,
        object? memberAttribute=null,object? typeAttribute=null,object? fallback=null)
        => options.Resolve(owner??type,member,type,axis,memberAttribute,typeAttribute,fallback);

    private static Decomposition? ShapeOf(MemberInfo? target)
    {
        if (target is null) return null;
        bool atomic = target.IsDefined(typeof(StructureSchemaScalarAttribute), inherit: false);
        bool structural = target.IsDefined(typeof(StructureSchemaStructureAttribute), inherit: false);
        if (atomic && structural)
            throw new InvalidOperationException($"Conflicting decomposition attributes on {target.Name}.");
        return atomic ? Decomposition.Atomic : structural ? Decomposition.Structural : null;
    }

    private ReflectionPlan Resolve(Type type,Type? owner,MemberInfo? member,bool element)
    {
        if(type.ContainsGenericParameters||type.IsByRefLike||type.IsPointer||type.IsByRef||
            type.IsFunctionPointer||type==typeof(void))
            throw new NotSupportedException($"Unsupported structure type: {type}.");
        var ruleMember=element?null:member;
        var nullable = Nullable.GetUnderlyingType(type);
        // Resolve the shape before applying type-wide scalar equality. A
        // structural exception should not inherit a scalar comparer, while
        // an explicit comparer on that same structural member is an error.
        object? shape = ShapeOf(ruleMember);
        object? equality = null;
        var attributeFormatter = element ? null : ReflectionPresentation.Formatter(member);
        if (depth == 1 && member is null && owner is null)
        {
            shape = options.Root;
            equality = options.RootEquality;
        }
        else if (member is not null && owner is not null)
        {
            var shapeAxis = element ? OptionAxis.ElementDecomposition : OptionAxis.Decomposition;
            var equalityAxis = element ? OptionAxis.ElementEquality : OptionAxis.Equality;
            shape = options.Rules.GetValueOrDefault(new(owner, member, shapeAxis))?.Value ?? shape;
            equality = options.Rules.GetValueOrDefault(new(owner, member, equalityAxis))?.Value;
        }
        var decomposition = shape ?? Rule(type, null, null, OptionAxis.Decomposition,
            typeAttribute: ShapeOf(nullable ?? type));
        if (shape is not Decomposition.Structural)
            equality ??= Rule(type, null, null, OptionAxis.Equality);
        if (decomposition is Decomposition.Atomic && ruleMember is not null && owner is not null &&
            (options.Rules.ContainsKey(new(owner, ruleMember, OptionAxis.Identity)) ||
             options.Rules.ContainsKey(new(owner, ruleMember, OptionAxis.ElementDecomposition)) ||
             options.Rules.ContainsKey(new(owner, ruleMember, OptionAxis.ElementEquality))))
            throw new InvalidOperationException("Element rules cannot be applied to an atomic collection.");
        if(decomposition is Decomposition.Atomic)
            return (ReflectionPlan)Create(nameof(ScalarPlan),[type],equality,attributeFormatter);
        var schema=ReflectionDescriptor.Get(type);
        bool knownScalar=schema.Shape==SchemaShape.Scalar||
            nullable is not null&&ReflectionDescriptor.Get(nullable).Shape==SchemaShape.Scalar;
        if(decomposition is not Decomposition.Structural&&knownScalar)
            return (ReflectionPlan)Create(nameof(ScalarPlan),[type],equality,attributeFormatter);
        if(equality is not null||attributeFormatter is not null)
            throw new InvalidOperationException("Scalar equality or formatting requires scalar decomposition.");
        if(nullable is not null)
        {
            if (knownScalar) throw new NotSupportedException("A scalar type cannot be expanded.");
            return (ReflectionPlan)Create(nameof(NullablePlan), [type], Build(nullable, owner, member, element));
        }

        var nullNode=(Func<PathSegment,StructureNode>)Create(nameof(NullFactory),[type]);
        if(schema.Shape!=SchemaShape.Object)
        {
            if (knownScalar) throw new NotSupportedException("A scalar type cannot be expanded.");
            return BindCollection(schema,nullNode,element?null:owner,element?null:member);
        }
        if(schema.Members.Length==0)
            throw new NotSupportedException($"No eligible members on {type}.");

        options.ValidateMembers(type,schema.Members.Select(m=>m.Member));
        var members=ImmutableArray.CreateBuilder<BoundReflectionMember>();
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var candidate in schema.Members)
        {
            var inclusion=Rule(candidate.ValueType,type,candidate.Member,OptionAxis.Inclusion,
                candidate.Member.IsDefined(typeof(global::Immutive.StructuralView.StructureSchemaIgnoreAttribute),false)?MemberInclusion.Ignore:null);
            if(inclusion is MemberInclusion.Ignore)continue;
            if(string.IsNullOrWhiteSpace(candidate.Id)||!ids.Add(candidate.Id))
                throw new InvalidOperationException($"Invalid or duplicate member ID on {type}.");
            var plan = Build(candidate.ValueType, type, candidate.Member);
            var name = DescribeMember(candidate, type, plan, automaticKeys);
            var getter=(Func<object,object?>)Create(nameof(Accessor),
                [candidate.Member.DeclaringType!,candidate.ValueType],candidate.Member);
            members.Add(new(name, getter, plan, candidate.Member));
        }
        foreach (var rule in additions ?? [])
        {
            if (rule.Reflection(type) is not { } extra) continue;
            if (!ids.Add(extra.Name.Id)) throw new ArgumentException("Duplicate member ID.");
            members.Add(extra);
        }
        return new ReflectionObjectPlan(type,nullNode,members.OrderBy(x=>x.Name.Id,StringComparer.Ordinal).ToImmutableArray());
    }

    private static PathSegment.Member DescribeMember(SchemaMember candidate, Type owner, ReflectionPlan plan,
        Dictionary<StructureResourceKey, MemberInfo>? automatic = null)
    {
        var display=ReflectionPresentation.Defaults(candidate, plan.DisplayEnums, automatic, out var label);
        var order=candidate.Member.GetCustomAttribute<global::Immutive.StructuralView.StructureDisplayOrderAttribute>(false)?.Order ??
            candidate.Member.GetCustomAttribute<DisplayAttribute>()?.GetOrder();
        var projectionDefaults=DisplayDefaults.WithOrder(display, order);
        return new PathSegment.Member(candidate.Id, candidate.Name, candidate.Member.DeclaringType, label, projectionDefaults, owner)
            { DisplayDefaults = display };
    }

    private static object Create(string name,Type[] arguments,params object?[] values)
    {
        var method=typeof(ReflectionPlanBuilder).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)!;
        try { return method.MakeGenericMethod(arguments).Invoke(null,values)!; }
        catch(TargetInvocationException ex) when(ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static ReflectionPlan ScalarPlan<T>(object? equality,object? attributeFormatter)
        => new ReflectionScalarPlan<T>((EqualityRule<T>?)equality,
            (Func<object?,CultureInfo,string?>?)attributeFormatter);
    private static ReflectionPlan NullablePlan<T>(ReflectionPlan underlying) => new ReflectionNullablePlan<T>(underlying);
    private static Func<PathSegment,StructureNode> NullFactory<T>()=>static s=>StructureNode.Scalar.Create(s,default(T));
    private static Func<object,object?> Accessor<T,TValue>(MemberInfo member)
        => ReflectionAccessors.Create<T,TValue>(member);
}
