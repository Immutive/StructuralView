using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;

namespace Immutive.StructuralView;

// Store formatting metadata only. No model, editor, validation context or ambient culture is captured.
// 表示用の情報だけを保持し、モデルや編集セッション、検証時の言語を保持しない。
internal sealed record ValidationText(StructureResourceKey Template, MemberInfo? Member = null, object? First = null, object? Second = null)
{
    private static StructuralResourceAttribute? Defaults(Type type) =>
        type.GetCustomAttribute<StructuralResourceAttribute>(false)
        ?? type.Assembly.GetCustomAttribute<StructuralResourceAttribute>();

    internal static ValidationText? Rule(Type type, string code) =>
        Defaults(type) is { } source ? new(new StructureResourceKey(source.ResourceType, type.Name + "_" + code)) : null;

    internal static ValidationText? For(MemberInfo member, ValidationAttribute attribute)
    {
        var type = member as Type ?? member.DeclaringType!;
        var source = Defaults(type);
        string code = attribute.GetType().Name;
        if (code.EndsWith("Attribute", StringComparison.Ordinal)) code = code[..^9];
        var resource = attribute.ErrorMessageResourceType ?? source?.ResourceType;
        if (resource == null) return null;
        var key = attribute.ErrorMessageResourceName ??
            (member is Type ? type.Name : type.Name + "_" + member.Name) + "_" + code;
        (object?, object?) args = attribute switch
        {
            RangeAttribute a => (a.Minimum, a.Maximum),
            StringLengthAttribute a => (a.MaximumLength, a.MinimumLength),
            MinLengthAttribute a => (a.Length, null),
            MaxLengthAttribute a => (a.Length, null),
            LengthAttribute a => (a.MinimumLength, a.MaximumLength),
            RegularExpressionAttribute a => (a.Pattern, null),
            _ => (null, null)
        };
        return new(new(resource, key), member, args.Item1, args.Item2);
    }

    internal string? Read(CultureInfo language)
    {
        var format = Template.GetString(language);
        if (format == null || Member == null) return format;
        var label = Member is Type ? null : Engine.ReflectionPresentation.Label(Member)?.Invoke(language);
        try { return string.Format(language, format, label ?? Member.Name, First, Second); }
        catch (FormatException) { return null; }
    }
}
