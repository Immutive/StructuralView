namespace Immutive.StructuralView.Engine;

// A declared logical field can expose a basic value type different from
// its actual storage type. The contract is supplied by the schema owner;
// it is never inferred by evaluating a field or inspecting a runtime value.
internal sealed record CatalogVariantDescriptor
{
    internal Type StorageType {get;}
    internal Type BasicType {get;}
    internal CatalogValueContract? Contract {get;}
    private Delegate? Extract {get;}

    // A runtime extractor does not declare a persistent semantic contract.
    private CatalogVariantDescriptor(Type storageType, Type basicType, Delegate extract)
    {
        StorageType = storageType;
        BasicType = basicType;
        Extract = extract;
    }

    internal static CatalogVariantDescriptor Runtime<TStorage, TBasic>(
        Func<TStorage, (bool IsValue, TBasic Value)> extract)
        => new(typeof(TStorage), typeof(TBasic), extract);

    private CatalogVariantDescriptor(Type storageType, Type basicType)
    {
        StorageType = storageType;
        BasicType = basicType;
    }

    internal static CatalogVariantDescriptor? Standard(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(global::Immutive.StructuralView.StructureReportValue<>))
                return new(type, current.GetGenericArguments()[0]);
        return null;
    }

    internal Func<TStorage, (bool IsValue, TBasic Value)> Extractor<TStorage, TBasic>()
    {
        if (StorageType == typeof(TStorage) && BasicType == typeof(TBasic))
        {
            if (Extract is Func<TStorage, (bool, TBasic)> extract) return extract;
            if (typeof(global::Immutive.StructuralView.StructureReportValue<TBasic>).IsAssignableFrom(StorageType))
                return static value => value is global::Immutive.StructuralView.StructureReportValue<TBasic>.Value item
                    ? (true, item.Data) : (false, default!);
        }
        throw new ArgumentException("Variant extractor type mismatch.");
    }

    private CatalogVariantDescriptor(Type storageType,Type basicType,CatalogValueContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        if(contract.Nullable && basicType.IsValueType && Nullable.GetUnderlyingType(basicType) is null)
            throw new ArgumentException("The basic type cannot represent null.",nameof(contract));
        if(contract.StorageNullable && storageType.IsValueType && Nullable.GetUnderlyingType(storageType) is null)
            throw new ArgumentException("The storage type cannot represent null.",nameof(contract));
        StorageType=storageType;
        BasicType=basicType;
        Contract=contract;
    }
}
