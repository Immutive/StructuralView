using System.Globalization;
using E = Immutive.StructuralView.Engine;
using System.Runtime.CompilerServices;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Diagnostics.CodeAnalysis;

namespace Immutive.StructuralView;

/// <summary>Request compile-time validation of rule signatures and generated rule bridges on this type.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class GenerateStructureValidationAttribute : Attribute;

/// <summary>Declare a static Boolean rule with one parameter per named member, in the supplied order.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class StructureRuleAttribute(params string[] members) : Attribute
{
    /// <summary>Untranslated member names in parameter order.</summary>
    public IReadOnlyList<string> Members { get; } = Array.AsReadOnly(members);
    /// <summary>Stable diagnostic code. Defaults to the rule method name.</summary>
    public string? Code { get; init; }
    /// <summary>Fallback text when no translation is available.</summary>
    public string? ErrorMessage { get; init; }
    /// <summary>Allow an explicitly confirmed commit despite this violation.</summary>
    public bool Warning { get; init; }
}

/// <summary>One rule violation and its affected targets. Use GetMessage for the current display language.</summary>
public sealed record StructureViolation(string Code, string Message, IReadOnlyList<string> Targets, bool Warning)
{
    /// <summary>Typed schema locations for results produced by validation. Use these for matching values.</summary>
    /// <remarks>Manually constructed text-only violations have no typed locations.</remarks>
    public IReadOnlyList<StructurePath> Paths { get; } = [];

    internal StructureViolation(string code, string message, E.StructurePath[] paths, bool warning)
        : this(code, message, Array.AsReadOnly(Array.ConvertAll(paths, Describe)), warning)
        => Paths = Array.AsReadOnly(Array.ConvertAll(paths, static path => new StructurePath(path)));

    // The slash-separated text is diagnostic only. Distinct keys may have identical text.
    private static string Describe(E.StructurePath path) => "$" + string.Concat(path.Select(segment =>
    {
        var text = segment switch
        {
            E.PathSegment.Member member => member.Id,
            E.PathSegment.Index index => index.Position.ToString(CultureInfo.InvariantCulture),
            E.PathSegment.Key { Value: DateTime or DateTimeOffset or TimeOnly } key =>
                ((IFormattable)key.Value).ToString("O", CultureInfo.InvariantCulture),
            E.PathSegment.Key key => Convert.ToString(key.Value, CultureInfo.InvariantCulture) ?? "",
            _ => throw new InvalidOperationException()
        };
        return "/" + text.Replace("~", "~0").Replace("/", "~1");
    }));

    internal ValidationText? Text { get; init; }

    /// <summary>Resolve a message for this view without running validation again.</summary>
    public string GetMessage(System.Globalization.CultureInfo language) => Text?.Read(language) ?? Message;
}

/// <summary>All diagnostics produced by one validation pass.</summary>
public sealed class StructureValidationResult
{
    internal StructureValidationResult(List<StructureViolation> issues) => Issues = issues.AsReadOnly();
    /// <summary>Errors and warnings, including shared rules with multiple targets.</summary>
    public IReadOnlyList<StructureViolation> Issues { get; }
    /// <summary>True when there are no errors. Warnings alone are valid.</summary>
    public bool IsValid => !Issues.Any(issue => !issue.Warning);
}

/// <summary>Validation of immutable snapshots using schema and model metadata.</summary>
public static partial class StructureValidation
{
    /// <summary>Check a constructed model. Set useGeneratedRules to false to invoke rules through reflection.</summary>
    [RequiresUnreferencedCode("Preserve model members, validation attributes and rule methods.")]
    public static StructureValidationResult Validate<T>(this StructureSchema<T> schema, T model,
        bool useGeneratedRules = true) => ValidateSnapshot(schema, model, useGeneratedRules, null);

    [RequiresUnreferencedCode("Preserve model members, validation attributes and rule methods.")]
    internal static StructureValidationResult ValidateSnapshot<T>(StructureSchema<T> schema, T model,
        bool useGeneratedRules, IReadOnlyDictionary<E.StructurePath, object?>? checkedValues,
        Func<E.StructurePath, object, bool>? checkedRow = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(model);
        if (schema.IsSelected)
            throw new ArgumentException("Validation requires a complete schema.", nameof(schema));
        var issues = new List<StructureViolation>();
        var active = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Dictionary<MemberInfo, ValidationAttribute[]>? validators = null;
        var source = schema.Catalog.ReadSource(model)
            ?? throw new ArgumentException("The mapped validation model is null.", nameof(model));
        Traverse(source, schema.Catalog.SourceRoot, E.StructurePath.Root);
        return new(issues);

        void Traverse(object value, E.SharedCatalogGraph.Node node, E.StructurePath path, bool row = false)
        {
            if (node.Shape.Kind == E.CatalogKind.Object)
                Walk(value, node, path, row);
            else if (node.Shape.Rows is { } rows)
            {
                var element = node.Children[^1].Child;
                if (element.Shape.Kind == E.CatalogKind.Scalar) return;
                foreach (var (key, item) in rows(value))
                    if (item is not null) Traverse(item, element, path.Append(key), row: true);
            }
        }

        void Walk(object instance, E.SharedCatalogGraph.Node node, E.StructurePath path, bool row)
        {
            if (row && checkedRow?.Invoke(path, instance) == true) return;
            if (!active.Add(instance)) throw new InvalidOperationException($"Cycle at {path}");
            var type = instance.GetType();
            var available = Members(type);
            bool AlreadyChecked(E.StructurePath target, object? value) =>
                checkedValues != null && checkedValues.TryGetValue(target, out var prior) && RuleCache.SameInput(prior, value);
            var values = new Dictionary<string, (Type Type, object? Value, E.StructurePath Path)>();
            ValidationContext? context = null;
            foreach (var edge in node.Children)
            {
                // Core owns the getter and row identity. Reflection supplies only validation metadata.
                // A virtual scalar without a matching CLR member has no annotations or rule inputs.
                if (edge.Member is not { Read: { } read } field) continue;
                var child = edge.Child;
                available.TryGetValue(field.Identity.Id, out var member);
                if (member is null && child.Shape.Kind == E.CatalogKind.Scalar) continue;
                var value = read(instance);
                var target = path.Append(field.Identity);
                if (member is not null)
                {
                    var declared = member is PropertyInfo prop ? prop.PropertyType : ((FieldInfo)member).FieldType;
                    values.Add(member.Name, (declared, value, target));
                    ValidateMember(member, value, target);
                }
                if (value is not null && child.Shape.Kind != E.CatalogKind.Scalar)
                    Traverse(value, child, target);
            }
            EvaluateRules(type, values, issues, useGeneratedRules, rule =>
                !rule.Members.All(name => values.TryGetValue(name, out var v) && AlreadyChecked(v.Path, v.Value)));
            foreach (var attr in Attributes(type))
                Check(attr, context ??= new ValidationContext(instance), instance, path);
            if (instance is IValidatableObject validatable)
                foreach (var result in validatable.Validate(context ??= new ValidationContext(instance)))
                    if (result is not null) Add(result, nameof(IValidatableObject), path);
            active.Remove(instance);

            void ValidateMember(MemberInfo member, object? value, E.StructurePath target)
            {
                var flags = Metadata(member);
                if (flags.Reusable)
                {
                    validators ??= new();
                    if (!validators.TryGetValue(member, out var attributes))
                        validators.Add(member, attributes = Attributes(member).ToArray());
                    if (!AlreadyChecked(target, value))
                        foreach (var attribute in attributes)
                            if (!attribute.IsValid(value))
                            {
                                var display = new ValidationContext(instance) { MemberName = member.Name }.DisplayName;
                                issues.Add(new(attribute.GetType().Name, attribute.FormatErrorMessage(display), [target], false)
                                    { Text = ValidationText.For(member, attribute) });
                            }
                }
                else if (flags.Validates)
                {
                    foreach (var attribute in Attributes(member))
                        if (!ValueOnly(attribute) || !AlreadyChecked(target, value))
                            Check(attribute, new ValidationContext(instance) { MemberName = member.Name }, value, target, member);
                }
            }

            void Check(ValidationAttribute attr, ValidationContext ctx, object? input, E.StructurePath target, MemberInfo? source = null)
            {
                if (attr.GetValidationResult(input, ctx) is { } result)
                    Add(result, attr.GetType().Name, target, ValidationText.For(source ?? type, attr));
            }

            void Add(ValidationResult result, string code, E.StructurePath fallback, ValidationText? text = null)
            {
                // An empty member name denotes a diagnostic on the object or attribute itself.
                var targets = result.MemberNames.Where(name => !string.IsNullOrWhiteSpace(name))
                    .Select(name => values.TryGetValue(name, out var v)
                        ? v.Path : path.Append(new E.PathSegment.Member(name)))
                    .DefaultIfEmpty(fallback).ToArray();
                issues.Add(new(code, result.ErrorMessage ?? code, targets, false) { Text = text });
            }
        }
    }

    // Weak keys allow plugin assemblies to unload. Never share model values or mutable validators.
    // 型に固有の情報のみを共有し、検証属性のインスタンスは呼び出しごとに取得する。
    private static readonly ConditionalWeakTable<MemberInfo, AttributeFlags> Flags = new();
    private sealed record AttributeFlags(bool Validates, bool Key, bool Generated, bool Reusable);
    internal static bool IsKey(MemberInfo member) => Metadata(member).Key;
    internal static IEnumerable<ValidationAttribute> Attributes(MemberInfo member) =>
        Metadata(member).Validates ? member.GetCustomAttributes<ValidationAttribute>() : Array.Empty<ValidationAttribute>();

    private static AttributeFlags Metadata(MemberInfo member) => Flags.GetValue(member, static m =>
    {
        var validates = m.IsDefined(typeof(ValidationAttribute));
        return new(validates, m.IsDefined(typeof(StructureSchemaKeyAttribute)),
            m is Type t && t.IsDefined(typeof(GenerateStructureValidationAttribute), false),
            validates && m is PropertyInfo or FieldInfo && m.DeclaringType?.BaseType == typeof(object) &&
            m.GetCustomAttributesData().All(CanReuse));
    });

    private static readonly ConditionalWeakTable<Type, Dictionary<string, MemberInfo>> MemberMaps = new();
    private static readonly ConditionalWeakTable<Type, Rule[]> Rules = new();
    private sealed record Rule(MethodInfo Method, StructureRuleAttribute Attribute, ParameterInfo[] Parameters,
        Lazy<Func<object?[], bool>?> Generated);

    [RequiresUnreferencedCode("Preserve validation rule methods.")]
    private static Func<object?[], bool>? Bridge(Type type, MethodInfo rule)
    {
        if (!Metadata(type).Generated) return null;
        var bridge = type.GetMethod("__SVValidate_" + rule.Name,
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        if (bridge != null && !bridge.IsDefined(typeof(CompilerGeneratedAttribute)))
            throw new InvalidOperationException($"Reserved validation method: {bridge.Name}");
        return bridge?.CreateDelegate<Func<object?[], bool>>();
    }

    [RequiresUnreferencedCode("Preserve schema members.")]
    internal static Dictionary<string, MemberInfo> Members(Type type) =>
        MemberMaps.GetValue(type, static t => t.GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m is FieldInfo || m is PropertyInfo { GetMethod.IsPublic: true } p && p.GetIndexParameters().Length == 0)
            .Where(m => !m.IsDefined(typeof(StructureSchemaIgnoreAttribute)))
            .ToDictionary(m => m.GetCustomAttribute<StructureSchemaMemberIdAttribute>()?.Id ?? m.Name));

    // Only built-in, context-free attributes may run before construction.
    // 元のモデルを候補としてカスタム属性に渡さない。
    internal static bool ValueOnly(ValidationAttribute attribute) =>
        attribute.GetType().Assembly == typeof(RequiredAttribute).Assembly &&
        attribute is RequiredAttribute or RangeAttribute or RegularExpressionAttribute or StringLengthAttribute
            or MinLengthAttribute or MaxLengthAttribute or LengthAttribute;

    [RequiresUnreferencedCode("Preserve validation rule methods.")]
    private static Rule[] RulesFor(Type type) => Rules.GetValue(type, static t =>
    {
        var found = new List<Rule>();
        foreach (var method in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
            if (method.GetCustomAttribute<StructureRuleAttribute>() is { } attribute)
                found.Add(new(method, attribute, method.GetParameters(), new(() => Bridge(t, method))));
        return found.ToArray();
    });

    // Only exact built-ins with no culture-dependent bound conversion are reusable within a scan.
    // 走査中の再利用は標準属性に限定し、派生属性や文字列からの境界値変換は通常経路に任せる。
    private static bool CanReuse(CustomAttributeData data)
    {
        var type = data.AttributeType;
        return !typeof(ValidationAttribute).IsAssignableFrom(type) ||
            type == typeof(RequiredAttribute) || type == typeof(StringLengthAttribute) ||
            type == typeof(RangeAttribute) && data.ConstructorArguments.Count == 2;
    }

    [RequiresUnreferencedCode("Preserve generated row validation methods.")]
    internal static Action<V, E.StructurePath, List<StructureViolation>>? RowPlan<V>(IEnumerable<StructureFieldInfo> columns)
    {
        var type = typeof(V);
        if (!type.IsSealed || Metadata(type).Validates ||
            typeof(IValidatableObject).IsAssignableFrom(type)) return null;
        var members = Members(type);
        var ids = new Dictionary<string, E.PathSegment.Member>();
        var annotated = new List<(MemberInfo Member, E.PathSegment.Member Suffix, ValidationAttribute[] Attributes)>();
        foreach (var column in columns)
        {
            if (column.Kind != StructureFieldKind.Scalar || column.MemberId is not { } id ||
                !members.TryGetValue(id, out var member) ||
                !ids.TryAdd(member.Name, column.Inner.Member!)) return null;
            if (!Metadata(member).Validates) continue;
            if (IsKey(member) || !Metadata(member).Reusable)
                return null;
            annotated.Add((member, ids[member.Name], Attributes(member).ToArray()));
        }
        if (ids.Count != members.Count) return null;
        var checks = new List<(Func<V, bool> Test, string Code, StructureRuleAttribute Rule, E.PathSegment.Member[] Paths)>();
        foreach (var rule in RulesFor(type))
        {
            // DataAnnotations use member metadata. Only custom rules require generated row delegates.
            // 標準属性だけの行には生成マーカーがなくても同じ検査を適用する。
            if (!Metadata(type).Generated) return null;
            var method = type.GetMethod("__SVRow_" + rule.Method.Name,
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (method == null || !method.IsDefined(typeof(CompilerGeneratedAttribute)) ||
                !rule.Attribute.Members.All(ids.ContainsKey)) return null;
            checks.Add((method.CreateDelegate<Func<V, bool>>(), rule.Attribute.Code ?? rule.Method.Name,
                rule.Attribute, rule.Attribute.Members.Select(name => ids[name]).ToArray()));
        }
        if (checks.Count == 0 && annotated.Count == 0) return null;
        return (row, path, issues) =>
        {
            foreach (var (member, suffix, attributes) in annotated)
            {
                var value = member is PropertyInfo property ? property.GetValue(row,
                    BindingFlags.DoNotWrapExceptions, null, null, null) : ((FieldInfo)member).GetValue(row);
                foreach (var attribute in attributes)
                {
                    if (attribute.IsValid(value)) continue;
                    issues.Add(new(attribute.GetType().Name, attribute.FormatErrorMessage(member.Name),
                        [path.Append(suffix)], false) { Text = ValidationText.For(member, attribute) });
                }
            }
            foreach (var (test, code, rule, paths) in checks)
                if (!test(row))
                    issues.Add(new(code, rule.ErrorMessage ?? code,
                        Array.ConvertAll(paths, path.Append), rule.Warning) { Text = ValidationText.Rule(type, code) });
        };
    }

    // Rule evaluation consumes typed values only. No model instance is needed.
    // 項目間ルールは型と値だけで判定し、モデルの構築を必要としない。
    [RequiresUnreferencedCode("Preserve validation rule methods.")]
    internal static void EvaluateRules(Type type,
        IReadOnlyDictionary<string, (Type Type, object? Value, E.StructurePath Path)> values,
        List<StructureViolation> issues, bool useGeneratedRules, Func<StructureRuleAttribute, bool>? include,
        RuleCache? cache = null, E.StructurePath? path = null)
    {
        bool AllInputsAvailable(StructureRuleAttribute rule)
        {
            for (int i = 0; i < rule.Members.Count; i++)
                if (!values.ContainsKey(rule.Members[i])) return false;
            return true;
        }

        path ??= E.StructurePath.Root;
        var rules = RulesFor(type);
        foreach (var (rule, attr, parameters, generated) in rules)
        {
            if (include != null ? !include(attr) : !AllInputsAvailable(attr)) continue;
            if (!rule.IsStatic || rule.IsGenericMethod || rule.ReturnType != typeof(bool) ||
                attr.Members.Count == 0 || parameters.Length != attr.Members.Count)
                throw new InvalidOperationException($"Invalid StructureRule: {type}.{rule.Name}");
            var args = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                if (!values.TryGetValue(attr.Members[i], out var v) || v.Type != parameters[i].ParameterType)
                    throw new InvalidOperationException($"Invalid StructureRule: {type}.{rule.Name}");
                args[i] = v.Value;
            }
            bool valid;
            if (cache == null || !cache.TryRead(path, rule, args, out valid))
            {
                var bridge = useGeneratedRules ? generated.Value : null;
                valid = bridge is null
                    ? (bool)rule.Invoke(null, BindingFlags.DoNotWrapExceptions, null, args, null)!
                    : bridge(args);
                cache?.Store(path, rule, args, valid);
            }
            if (!valid)
            {
                var code = attr.Code ?? rule.Name;
                issues.Add(new(code, attr.ErrorMessage ?? code,
                    attr.Members.Select(name => values[name].Path).ToArray(), attr.Warning) { Text = ValidationText.Rule(type, code) });
            }
        }
    }
}
