using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Diagnostics.CodeAnalysis;

namespace Immutive.StructuralView;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class GenerateStructureValidationAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class StructureRuleAttribute(params string[] members) : Attribute
{
    public IReadOnlyList<string> Members { get; } = Array.AsReadOnly(members);
    public string? Code { get; init; }
    public string? ErrorMessage { get; init; }
    public bool Warning { get; init; }
}

public sealed record StructureViolation(string Code, string Message, IReadOnlyList<string> Targets, bool Warning);

public sealed class StructureValidationResult
{
    internal StructureValidationResult(List<StructureViolation> issues) => Issues = issues.AsReadOnly();
    public IReadOnlyList<StructureViolation> Issues { get; }
    public bool IsValid => !Issues.Any(issue => !issue.Warning);
}

public static class StructureValidation
{
    [RequiresUnreferencedCode("Preserve model members, validation attributes and rule methods.")]
    public static StructureValidationResult Validate<T>(this StructureSchema<T> schema, T model,
        bool useGeneratedRules = true) => ValidateSnapshot(schema, model, useGeneratedRules, null);

    [RequiresUnreferencedCode("Preserve model members, validation attributes and rule methods.")]
    internal static StructureValidationResult ValidateSnapshot<T>(StructureSchema<T> schema, T model,
        bool useGeneratedRules, IReadOnlyDictionary<string, object?>? checkedValues)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(model);
        var issues = new List<StructureViolation>();
        var active = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Walk(model, null, "$");
        return new(issues);

        void Walk(object instance, StructureFieldInfo? parent, string path)
        {
            if (!active.Add(instance)) throw new InvalidOperationException($"Cycle at {path}");
            var type = instance.GetType();
            var available = Members(type);
            bool AlreadyChecked(string target, object? value) =>
                checkedValues != null && checkedValues.TryGetValue(target, out var prior) && RuleCache.SameInput(prior, value);
            var values = new Dictionary<string, (Type Type, object? Value, string Path)>();
            var context = new ValidationContext(instance);
            foreach (var field in schema.GetFields(parent))
            {
                if (field.IsMapKey) continue;
                if (!available.TryGetValue(field.MemberId ?? field.Id, out var member))
                    throw new NotSupportedException($"No public member for {path}/{field.Id}");
                var value = member is PropertyInfo p ? p.GetValue(instance) : ((FieldInfo)member).GetValue(instance);
                var declared = member is PropertyInfo prop ? prop.PropertyType : ((FieldInfo)member).FieldType;
                var target = path + "/" + Escape(field.MemberId ?? field.Id);
                values.Add(member.Name, (declared, value, target));
                foreach (var attribute in member.GetCustomAttributes<ValidationAttribute>())
                    if (!ValueOnly(attribute) || !AlreadyChecked(target, value))
                        Check(attribute, new ValidationContext(instance) { MemberName = member.Name }, value, target);
                if (value is null || field.Kind == StructureFieldKind.Scalar) continue;
                if (field.Kind == StructureFieldKind.Group) Walk(value, field, target);
                else if (value is IEnumerable rows)
                {
                    var element = schema.GetFields(field).Single(f => !f.IsMapKey);
                    if (element.Kind == StructureFieldKind.Repeated)
                        throw new NotSupportedException($"Nested collections need an explicit group at {target}");
                    int index = 0;
                    foreach (var row in rows)
                    {
                        object? item = row;
                        object key = index++;
                        if (item is null) continue;
                        if (field.Repetition == StructureRepeatKind.Map)
                        {
                            key = item.GetType().GetProperty("Key")!.GetValue(item)!;
                            item = item.GetType().GetProperty("Value")!.GetValue(item);
                        }
                        else if (field.Repetition == StructureRepeatKind.KeyedSequence)
                        {
                            var identity = item.GetType().GetMembers().Single(m => m.IsDefined(typeof(StructureSchemaKeyAttribute)));
                            key = (identity is PropertyInfo k ? k.GetValue(item) : ((FieldInfo)identity).GetValue(item))!;
                        }
                        if (item is not null && element.Kind == StructureFieldKind.Group)
                            Walk(item, element, target + "/" + Escape(Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture)!));
                    }
                }
            }
            EvaluateRules(type, values, issues, useGeneratedRules, rule =>
                !rule.Members.All(name => values.TryGetValue(name, out var v) && AlreadyChecked(v.Path, v.Value)));
            foreach (var attr in type.GetCustomAttributes<ValidationAttribute>())
                Check(attr, context, instance, path);
            if (instance is IValidatableObject validatable)
                foreach (var result in validatable.Validate(context))
                    if (result is not null) Add(result, nameof(IValidatableObject), path);
            active.Remove(instance);

            void Check(ValidationAttribute attr, ValidationContext ctx, object? input, string target)
            {
                if (attr.GetValidationResult(input, ctx) is { } result)
                    Add(result, attr.GetType().Name, target);
            }

            void Add(ValidationResult result, string code, string fallback)
            {
                var targets = result.MemberNames.Select(name => values.TryGetValue(name, out var v)
                    ? v.Path : path + "/" + Escape(name)).DefaultIfEmpty(fallback).ToArray();
                issues.Add(new(code, result.ErrorMessage ?? code, Array.AsReadOnly(targets), false));
            }
        }
    }

    [RequiresUnreferencedCode("Preserve schema members.")]
    internal static Dictionary<string, MemberInfo> Members(Type type) =>
        type.GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m is FieldInfo || m is PropertyInfo { GetMethod.IsPublic: true } p && p.GetIndexParameters().Length == 0)
            .Where(m => !m.IsDefined(typeof(StructureSchemaIgnoreAttribute)))
            .ToDictionary(m => m.GetCustomAttribute<StructureSchemaMemberIdAttribute>()?.Id ?? m.Name);

    // Only built-in, context-free attributes may run before construction.
    // 元のモデルを候補としてカスタム属性に渡さない。
    internal static bool ValueOnly(ValidationAttribute attribute) =>
        attribute.GetType().Assembly == typeof(RequiredAttribute).Assembly &&
        attribute is RequiredAttribute or RangeAttribute or RegularExpressionAttribute or StringLengthAttribute
            or MinLengthAttribute or MaxLengthAttribute or LengthAttribute;

    // Rule evaluation consumes typed values only. No model instance is needed.
    // 項目間ルールは型と値だけで判定し、モデルの構築を必要としない。
    [RequiresUnreferencedCode("Preserve validation rule methods.")]
    internal static void EvaluateRules(Type type,
        IReadOnlyDictionary<string, (Type Type, object? Value, string Path)> values,
        List<StructureViolation> issues, bool useGeneratedRules, Func<StructureRuleAttribute, bool> include,
        RuleCache? cache = null, string path = "$")
    {
        foreach (var rule in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
        {
            if (rule.GetCustomAttribute<StructureRuleAttribute>() is not { } attr) continue;
            var parameters = rule.GetParameters();
            if (!include(attr)) continue;
            if (!rule.IsStatic || rule.IsGenericMethod || rule.ReturnType != typeof(bool) ||
                attr.Members.Count == 0 || parameters.Length != attr.Members.Count ||
                attr.Members.Where((name, i) => !values.TryGetValue(name, out var v) || v.Type != parameters[i].ParameterType).Any())
                throw new InvalidOperationException($"Invalid StructureRule: {type}.{rule.Name}");
            var args = attr.Members.Select(name => values[name].Value).ToArray();
            bool valid;
            if (cache == null || !cache.TryRead(path, rule, args, out valid))
            {
                var bridge = useGeneratedRules && type.IsDefined(typeof(GenerateStructureValidationAttribute), false)
                    ? type.GetMethod("__SVValidate_" + rule.Name,
                        BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) : null;
                if (bridge != null && !bridge.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute)))
                    throw new InvalidOperationException($"Reserved validation method: {bridge.Name}");
                valid = bridge is null
                    ? (bool)rule.Invoke(null, BindingFlags.DoNotWrapExceptions, null, args, null)!
                    : bridge.CreateDelegate<Func<object?[], bool>>()(args);
                cache?.Store(path, rule, args, valid);
            }
            if (!valid)
            {
                var code = attr.Code ?? rule.Name;
                issues.Add(new(code, attr.ErrorMessage ?? code,
                    Array.AsReadOnly(attr.Members.Select(name => values[name].Path).ToArray()), attr.Warning));
            }
        }
    }

    internal static string Escape(string segment) => segment.Replace("~", "~0").Replace("/", "~1");
}
