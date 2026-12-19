using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;

namespace Immutive.StructuralView.Engine;

internal static partial class ReflectionPresentation
{
    private static StructureDisplayResourceAttribute? DefaultResource(Type owner)
        => owner.GetCustomAttribute<StructuralResourceAttribute>(false)
            ?? owner.GetCustomAttribute<StructureDisplayResourceAttribute>(false)
            ?? owner.Assembly.GetCustomAttribute<StructuralResourceAttribute>()
            ?? owner.Assembly.GetCustomAttribute<StructureDisplayResourceAttribute>();

    internal static Func<CultureInfo, string?>? Label(MemberInfo member,
        ICollection<StructureResourceKey>? required = null, Dictionary<StructureResourceKey, MemberInfo>? automatic = null)
    {
        var individual = member.GetCustomAttribute<StructureDisplayResourceKeyAttribute>(false);
        var display = member.GetCustomAttribute<DisplayAttribute>();
        var name = member.GetCustomAttribute<StructureDisplayNameAttribute>(false);
        if (name is not null || display?.Name is not null || display?.ResourceType is not null)
        {
            if (individual is not null)
                throw new InvalidOperationException($"Conflicting display names on {member}.");
            if (name is null && display is { ResourceType: { } type, Name: { } key })
                required?.Add(new(type, key));
            return ExplicitLabel(member, name, display);
        }

        var owner = member.DeclaringType!;
        var defaults = DefaultResource(owner);
        if (defaults is null && individual is null) return null;
        var resource = individual?.ResourceType ?? defaults?.ResourceType ??
            throw new InvalidOperationException($"Missing display resource type for {member}.");
        var id = member.GetCustomAttribute<StructureSchemaMemberIdAttribute>()?.Id ?? member.Name;
        var label = new StructureResourceKey(resource, individual?.Key ?? DisplayResourcePattern.Key(
            defaults!.KeyPattern, owner.Name.Split('`')[0], member.Name, owner.IsEnum ? member.Name : id, owner.Namespace ?? ""));
        if (individual is null && automatic is not null && !automatic.TryAdd(label, member))
        {
            var previous = automatic[label];
            if (previous.Module != member.Module || previous.MetadataToken != member.MetadataToken)
                throw new InvalidOperationException($"Automatic key '{label.Key}' is shared by {previous} and {member}.");
        }
        required?.Add(label);
        return label.GetString;
    }

    internal static DisplayDefaults? Defaults(SchemaMember candidate, ImmutableArray<Type> enums,
        Dictionary<StructureResourceKey, MemberInfo>? automatic,
        out Func<CultureInfo, string?>? label)
    {
        var member = candidate.Member;
        var required = new List<StructureResourceKey>();
        label = Label(member, required, automatic);
        var display = member.GetCustomAttribute<StructureDisplayAttribute>(false);
        IncludeEnums(enums, required, automatic);
        var defaultResource = display?.FlattenSeparatorKey is null ? null : DefaultResource(member.DeclaringType!)?.ResourceType;
        return DisplayDefaults.Create(display, [.. required], defaultResource);
    }

    internal static DisplayDefaults? EnumDefaults(ImmutableArray<Type> enums)
    {
        var required = new List<StructureResourceKey>();
        IncludeEnums(enums, required, []);
        return DisplayDefaults.Create(null, [.. required], null);
    }

    private static void IncludeEnums(ImmutableArray<Type> enums, List<StructureResourceKey> required,
        Dictionary<StructureResourceKey, MemberInfo>? automatic)
    {
        foreach (var enumType in enums)
            foreach (var field in enumType.GetFields(BindingFlags.Static | BindingFlags.Public))
                _ = Label(field, required, automatic);
    }
}
