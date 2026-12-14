using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Immutive.StructuralView.Engine;

internal enum SchemaShape { Scalar, Flags, Nullable, Sequence, Rectangular, Map, Set, Object }

internal sealed record SchemaMember(MemberInfo Member, Type ValueType)
{
    internal string Name => Member.Name;
    internal string Id => Member.GetCustomAttribute<global::Immutive.StructuralView.StructureSchemaMemberIdAttribute>() is { } current
        ? current.Id : Name;
}

internal sealed record ReflectionTypeSchema(Type DeclaredType, SchemaShape Shape,
    ImmutableArray<Type> Arguments, ImmutableArray<SchemaMember> Members);

/// <summary>Metadata discovery only. No getters, domain values, or options are cached.</summary>
internal static class ReflectionDescriptor
{
    private static readonly ConditionalWeakTable<Type,ReflectionTypeSchema> Cache = new();

    [RequiresUnreferencedCode("Reflection inspection requires public member and collection metadata.")]
    internal static ReflectionTypeSchema Get(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Cache.GetValue(type,static t=>Discover(t));
    }

    [RequiresUnreferencedCode("Reflection inspection requires public member and collection metadata.")]
    private static ReflectionTypeSchema Discover(Type type)
    {
        if(type.ContainsGenericParameters || type.IsByRefLike || type.IsPointer ||
           type.IsByRef || type.IsFunctionPointer || type == typeof(void))
            throw new NotSupportedException($"Unsupported structure type: {type}.");
        if(type.IsArray && !type.IsSZArray)
        {
            if (type.GetArrayRank() is < 2 or > 32)
                throw new NotSupportedException("Expected a zero-based vector or a rectangular array of rank 2 through 32.");
            return new(type,SchemaShape.Rectangular,[type.GetElementType()!],[]);
        }

        if(Nullable.GetUnderlyingType(type) is Type inner)
            return new(type,SchemaShape.Nullable,[inner],[]);
        if(type.IsEnum)
            return new(type,type.IsDefined(typeof(FlagsAttribute),false)?SchemaShape.Flags:SchemaShape.Scalar,[],[]);
        for(Type? current=type;current is not null;current=current.BaseType)
            if(current.Assembly==typeof(global::Immutive.StructuralView.StructureReportValue<>).Assembly && current.IsGenericType &&
                KnownScalarTypes.IsReportValueDefinition(current.GetGenericTypeDefinition().FullName))
                return new(type,SchemaShape.Scalar,[],[]);
        if(KnownScalarTypes.Contains(type.FullName) &&
           (type.Assembly==typeof(object).Assembly || type==typeof(System.Numerics.BigInteger) ||
            type==typeof(System.Numerics.Complex)))
            return new(type,SchemaShape.Scalar,[],[]);

        var interfaces=type.GetInterfaces().Append(type).Where(x=>x.IsGenericType).Distinct().ToArray();
        Type? Find(Type definition)
        {
            var matches=interfaces.Where(x=>x.GetGenericTypeDefinition()==definition).ToArray();
            if(matches.Length>1)
                throw new NotSupportedException($"Ambiguous {definition.Name} domain on {type}.");
            return matches.SingleOrDefault();
        }

        var map=Find(typeof(IReadOnlyDictionary<,>));
        var set=Find(typeof(IReadOnlySet<>));
        if (map is not null && set is not null)
            throw new NotSupportedException($"Ambiguous collection domain on {type}.");
        var collection=map ?? set ?? Find(typeof(IReadOnlyCollection<>));
        if(collection is not null)
        {
            var shape=map is not null?SchemaShape.Map:
                set is not null?SchemaShape.Set:SchemaShape.Sequence;
            return new(type,shape,collection.GetGenericArguments().ToImmutableArray(),[]);
        }
        if(typeof(System.Collections.IEnumerable).IsAssignableFrom(type))
            throw new NotSupportedException($"Arbitrary IEnumerable is not a supported collection domain: {type}.");
        // The object shape is declared-type based; never expand a runtime subtype.
        if(type.IsClass || type.IsValueType || type.IsInterface)
            return new(type,SchemaShape.Object,[],DiscoverMembers(type));
        throw new NotSupportedException($"Unsupported inspection type: {type}.");
    }

    [RequiresUnreferencedCode("Reflection inspection requires public member metadata.")]
    private static ImmutableArray<SchemaMember> DiscoverMembers(Type type)
    {
        const BindingFlags flags=BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly;
        var candidates=new Dictionary<string,List<SchemaMember>>(StringComparer.Ordinal);
        IEnumerable<Type> Owners()
        {
            if(type.IsInterface)
            {
                yield return type;
                foreach(var parent in type.GetInterfaces())yield return parent;
            }
            else
                for(Type? current=type;current is not null;current=current.BaseType)
                    yield return current;
        }
        foreach(var owner in Owners())
        {
            foreach(var member in owner.GetMembers(flags).OrderBy(m=>m.Name,StringComparer.Ordinal))
            {
                Type? valueType=member switch
                {
                    PropertyInfo p when p.GetMethod is { IsPublic:true, IsStatic:false } &&
                        p.GetIndexParameters().Length==0 => p.PropertyType,
                    FieldInfo f when !f.IsStatic => f.FieldType,
                    _=>null
                };
                if(valueType is null)continue;
                if(!candidates.TryGetValue(member.Name,out var list))
                    candidates.Add(member.Name,list=[]);
                list.Add(new SchemaMember(member,valueType));
            }
        }
        var members=ImmutableArray.CreateBuilder<SchemaMember>(candidates.Count);
        foreach(var pair in candidates.OrderBy(x=>x.Key,StringComparer.Ordinal))
        {
            var list=pair.Value;
            // Select maximal declaring types, independent of interface enumeration order.
            var maximal=list.Where(candidate=>!list.Any(other=>
                other.Member.DeclaringType!=candidate.Member.DeclaringType &&
                candidate.Member.DeclaringType!.IsAssignableFrom(other.Member.DeclaringType!))).ToArray();
            if(maximal.Length!=1)
                throw new NotSupportedException($"Ambiguous inherited member {pair.Key} on {type}.");
            members.Add(maximal[0]);
        }
        // Keep ignored and unsupported member types here: options decide projection
        // before a selected member is recursively resolved into a plan.
        return members.MoveToImmutable();
    }
}
