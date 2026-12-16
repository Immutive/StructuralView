using System.Globalization;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>スキーマ内の単一値と、経路上の繰り返しで要素を選ぶ条件です。</summary>
public abstract class StructureSelection<T>
{
    internal StructureSelection() { }
    internal abstract E.FieldSelection Bind(DefinitionContext target);
}

/// <summary>定義した単一値の型付きハンドルです。</summary>
public sealed partial class StructureField<T, TValue> : StructureSelection<T>
{
    internal DefinitionContext Context { get; }
    internal DefinitionPath Path { get; }
    internal StructureField(DefinitionContext context, DefinitionPath path)
    {
        Context = context;
        Path = path;
    }

    /// <summary>この配置における安定した項目 ID です。</summary>
    public string Id => Context.Find(Path).Reference.FieldId.Value;

    /// <summary>指定した UI カルチャの表示名を返します。</summary>
    public string GetDisplayName(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return Context.Find(Path).GetDisplayName(new(culture, culture));
    }

    internal override E.FieldSelection Bind(DefinitionContext target)
    {
        return new(typeof(TValue), Validate(target).Reference);
    }

    internal E.FieldDefinition Validate(DefinitionContext target)
    {
        Context.RequireFamily(target);
        if (ReferenceEquals(Context, target)) return target.Find(Path);
        Context.RequireSamePath(target, Path);
        var definition = target.Find(Path);
        RequireDeclaration(definition);
        return definition;
    }

    internal void RequireDeclaration(E.FieldDefinition target)
    {
        if (!Context.Find(Path).SameDeclaration(target))
            throw new ArgumentException("The field comes from a different declaration at this path.");
    }
}

// 表示条件だけは、選択先のスキーマで上書きされた書式を使うため Select まで解決を待つ。
internal readonly struct ElementRule
{
    private readonly E.ElementSelector? selector;
    internal bool SelectsAll => selector?.SelectsAll == true;
    private readonly Func<DefinitionContext, E.ElementSelector>? display;

    internal ElementRule(E.ElementSelector selector) => this.selector = selector;
    internal ElementRule(Func<DefinitionContext, E.ElementSelector> display) => this.display = display;
    internal E.ElementSelector Resolve(DefinitionContext target) => selector ?? display!(target);
}

internal sealed class PlacedSelection<T, TValue>(DefinitionContext context, DefinitionPath path,
    ElementRule[] selectors, DeclarationPath[] declarations, E.PathSegment.Member? addition = null) : StructureSelection<T>
{
    internal override E.FieldSelection Bind(DefinitionContext target)
    {
        context.RequireFamily(target);
        foreach (var declaration in declarations) declaration.Validate(target);
        var field = target.Find(path);
        if (addition is not null && !ReferenceEquals(field.Member, addition))
            throw new ArgumentException("The added field does not belong to this placement.");
        var resolved = new E.ElementSelector[selectors.Length];
        for (int i = 0; i < selectors.Length; i++) resolved[i] = selectors[i].Resolve(target);
        return new(typeof(TValue), field.Reference, resolved);
    }
}

/// <summary>スキーマ内の繰り返しと、その要素の定義です。</summary>
public sealed class StructureRepeat<T, TElement>
{
    private readonly Func<StructureSchema<TElement>> element;
    internal DefinitionContext Context { get; }
    internal DefinitionPath Path { get; }
    internal ElementRule[] OuterSelectors { get; }
    internal DeclarationPath[] Declarations { get; }

    internal StructureRepeat(DefinitionContext context, DefinitionPath path, ElementRule[] outerSelectors,
        StructureSchema<TElement> element, DeclarationPath[]? declarations = null)
        : this(context, path, outerSelectors, () => element, declarations) { }

    internal StructureRepeat(DefinitionContext context, DefinitionPath path, ElementRule[] outerSelectors,
        Func<StructureSchema<TElement>> element, DeclarationPath[]? declarations = null)
    {
        Context = context;
        Path = path;
        OuterSelectors = outerSelectors;
        this.element = element;
        Declarations = declarations ?? [new(context, path, DefinitionPath.Members([]))];
    }

    /// <summary>一つの要素を読む、再利用可能なスキーマです。</summary>
    public StructureSchema<TElement> Element => element();

    /// <summary>この入力に存在するすべての要素を選びます。</summary>
    public StructureElementSelection<T, TElement> All() => Bind(E.ElementSelector.All(Scope()));

    /// <summary>キーで照合する繰り返しから、指定したキーを選びます。</summary>
    public StructureElementSelection<T, TElement> ByKey<TKey>(TKey key)
    {
        var definition = Context.Find(Path);
        if (definition.Repetition?.KeyType != typeof(TKey))
            throw new ArgumentException("The key type does not match this repeated field.", nameof(key));
        return Bind(E.ElementSelector.ByKey(Scope(), key));
    }

    /// <summary>位置で照合する列から、元の 0 始まりの位置を選びます。</summary>
    public StructureElementSelection<T, TElement> ByIndex(int index)
    {
        if (Context.Find(Path).Repetition?.Kind != E.GroupKind.Sequence)
            throw new ArgumentException("Index selection requires a positional sequence.", nameof(index));
        return Bind(E.ElementSelector.ByIndex(Scope(), index));
    }

    /// <summary>要素内の単一値で要素を選びます。比較時は左右の一方でも一致した要素を対象にします。</summary>
    public StructureElementSelection<T, TElement> Where<TValue>(StructureField<TElement, TValue> field, Func<TValue, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(predicate);
        var condition = ConditionField(field);
        return Filter(new ElementRule(E.ElementSelector.Where(Scope(), condition.Reference, predicate)), condition.Declaration);
    }

    /// <summary>指定した言語と書式で表示した文字列に一致する要素を選びます。</summary>
    /// <remarks>比較時は片側でも条件に合えば両側の元値を比較します。条件を含む選択は保存できません。</remarks>
    public StructureElementSelection<T, TElement> WhereDisplayValue<TValue>(
        StructureField<TElement, TValue> field, StructureStyle style, Func<string, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(predicate);
        var condition = ConditionField(field);
        var scope = Scope();
        var display = style.Context();
        // 同じ条件を複数項目が共有する場合も、各要素での判定は一度だけにする。
        var filters = new ConditionalWeakTable<DefinitionContext, E.ElementSelector>();
        E.ElementSelector Create(DefinitionContext target) => E.ElementSelector.WhereDisplayValue(
            scope, condition.Reference, display, predicate,
            style.Configuration(target.Owner<T>().Presentation).Presentation);
        var rule = new ElementRule(target => filters.GetValue(target, Create));
        return Filter(rule, condition.Declaration);
    }

    private StructureElementSelection<T, TElement> Filter(ElementRule rule, DeclarationPath condition)
        => new(new(Context, Path.Element(), [.. OuterSelectors, rule], Element, [.. Declarations, condition]));

    private (E.FieldReference Reference, DeclarationPath Declaration) ConditionField<TValue>(
        StructureField<TElement, TValue> field)
    {
        field.Context.RequireFamily(Element.Context);
        var declaration = new DeclarationPath(field.Context, field.Path, Path.Element());
        declaration.Validate(Context);
        return (Context.Find(Path.Element().Concat(field.Path)).Reference, declaration);
    }

    internal E.FieldDefinition Validate(DefinitionContext target)
    {
        Context.RequireFamily(target);
        foreach (var declaration in Declarations) declaration.Validate(target);
        var definition = target.Find(Path);
        if (definition.Repetition?.ElementType != typeof(TElement))
            throw new ArgumentException("The repeated element type does not match.");
        return definition;
    }

    private E.FieldReference Scope() => Validate(Context).Reference;

    private StructureElementSelection<T, TElement> Bind(E.ElementSelector selector)
        => new(new(Context, Path.Element(), [.. OuterSelectors, new ElementRule(selector)], Element, Declarations));
}

/// <summary>繰り返し要素の選択条件を保持し、その内側の項目へ進むための指定です。</summary>
/// <remarks>入力値や取得済みノードは保持しません。All/Whereに一致する要素は0件以上で、ByKey/ByIndexは到達した親ごとに適用します。入力の評価はRead/Compareで行います。</remarks>
public sealed class StructureElementSelection<T, TElement>
{
    private readonly Placement<T, TElement> placement;
    internal StructureElementSelection(Placement<T, TElement> placement) => this.placement = placement;

    /// <summary>選択対象の各要素に属する値項目を指定します。この時点では値を取得しません。</summary>
    public StructureSelection<T> Get<TValue>(StructureField<TElement, TValue> field) => placement.Get(field);

    /// <summary>この要素に一括追加した項目を選びます。</summary>
    public StructureSelection<T> Get<TValue>(StructureAddedField<TElement, TValue> field) => placement.Get(field);

    /// <summary>選択対象の各要素に属するグループへ進みます。</summary>
    public StructureGroup<T, TChild> Group<TChild>(StructureGroup<TElement, TChild> group) => placement.Group(group);

    /// <summary>選択対象の各要素に属する内側の繰り返しへ進みます。</summary>
    public StructureRepeat<T, TChild> Repeat<TChild>(StructureRepeat<TElement, TChild> repeat) => placement.Repeat(repeat);
}

/// <summary>再利用可能な定義を配置したグループです。</summary>
public sealed class StructureGroup<T, TGroup>
{
    internal Placement<T, TGroup> Placement { get; }
    internal StructureGroup(Placement<T, TGroup> placement) => Placement = placement;

    /// <summary>このグループの再利用可能な定義です。</summary>
    public StructureSchema<TGroup> Definition => Placement.Definition;

    /// <summary>このグループに属する単一値を選びます。</summary>
    public StructureSelection<T> Get<TValue>(StructureField<TGroup, TValue> field) => Placement.Get(field);

    /// <summary>このグループに一括追加した項目を選びます。</summary>
    public StructureSelection<T> Get<TValue>(StructureAddedField<TGroup, TValue> field) => Placement.Get(field);

    /// <summary>内側のグループを選びます。</summary>
    public StructureGroup<T, TChild> GroupOf<TChild>(StructureGroup<TGroup, TChild> group) => Placement.Group(group);

    /// <summary>内側の繰り返しを選びます。</summary>
    public StructureRepeat<T, TChild> Repeat<TChild>(StructureRepeat<TGroup, TChild> repeat) => Placement.Repeat(repeat);
}

internal sealed class Placement<T, TChild>(DefinitionContext context, DefinitionPath prefix,
    ElementRule[] selectors, StructureSchema<TChild> definition, DeclarationPath[]? declarations = null)
{
    internal DefinitionContext Context => context;
    internal DefinitionPath Prefix => prefix;
    internal StructureSchema<TChild> Definition => definition;
    internal bool HasElementSelectors => selectors.Length != 0;
    internal DeclarationPath[] Declarations { get; } = declarations ?? [new(context, prefix, DefinitionPath.Members([]))];

    internal void Validate(DefinitionContext target)
    {
        context.RequireFamily(target);
        foreach (var declaration in Declarations) declaration.Validate(target);
    }

    internal StructureSelection<T> Get<TValue>(StructureField<TChild, TValue> field)
    {
        ArgumentNullException.ThrowIfNull(field);
        field.Context.RequireFamily(definition.Context);
        return new PlacedSelection<T, TValue>(context, prefix.Concat(field.Path), selectors,
            [.. Declarations, new(field.Context, field.Path, prefix)]);
    }

    internal StructureSelection<T> Get<TValue>(StructureAddedField<TChild, TValue> field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return new PlacedSelection<T, TValue>(context, prefix.Concat(field.Path), selectors, Declarations, field.Member);
    }

    internal StructureGroup<T, TNext> Group<TNext>(StructureGroup<TChild, TNext> group)
    {
        ArgumentNullException.ThrowIfNull(group);
        group.Placement.Context.RequireFamily(definition.Context);
        if (group.Placement.HasElementSelectors)
            throw new ArgumentException("Bind nested groups from the enclosing element.", nameof(group));
        return new(new(context, prefix.Concat(group.Placement.Prefix), selectors, group.Definition,
            [.. Declarations, .. group.Placement.Declarations.Select(item => item.Rebase(prefix))]));
    }

    internal StructureRepeat<T, TNext> Repeat<TNext>(StructureRepeat<TChild, TNext> repeat)
    {
        ArgumentNullException.ThrowIfNull(repeat);
        repeat.Context.RequireFamily(definition.Context);
        if (repeat.OuterSelectors.Length != 0)
            throw new ArgumentException("Bind nested repeats from the enclosing element.", nameof(repeat));
        return new(context, prefix.Concat(repeat.Path), selectors, repeat.Element,
            [.. Declarations, .. repeat.Declarations.Select(item => item.Rebase(prefix))]);
    }
}

internal sealed class DeclarationPath(DefinitionContext source, DefinitionPath path, DefinitionPath targetPrefix)
{
    private DefinitionContext Source => source;
    private DefinitionPath Path => path;
    private DefinitionPath TargetPrefix => targetPrefix;
    private DefinitionPath? placedPath;
    internal DeclarationPath Rebase(DefinitionPath prefix) => new(Source, Path, prefix.Concat(TargetPrefix));

    internal void Validate(DefinitionContext target)
    {
        if (ReferenceEquals(Source, target) && TargetPrefix.Steps.Length == 0) return;
        var source = Source.Declarations(Path);
        var destination = target.Declarations(PlacedPath());
        var offset = TargetPrefix.Steps.Length;
        for (int index = 0; index < source.Length; index++)
        {
            if (!source[index].SameDeclaration(destination[offset + index]))
                throw new ArgumentException("The placed field or an ancestor comes from a different declaration.");
        }
    }

    private DefinitionPath PlacedPath()
    {
        if (TargetPrefix.Steps.Length == 0) return Path;
        return Volatile.Read(ref placedPath) ??
            Interlocked.CompareExchange(ref placedPath, TargetPrefix.Concat(Path), null) ?? placedPath!;
    }
}

internal sealed partial class DefinitionContext
{
    private readonly object family;
    private readonly bool reflection;
    private readonly Dictionary<string, DefinitionMember> members;
    private readonly Dictionary<E.FieldReference, object> childSchemas;
    private Type? sourceType;
    private object? ownerSchema;

    internal DefinitionContext(object family, bool reflection = false, DefinitionContext? source = null)
    {
        this.family = family;
        this.reflection = source?.reflection ?? reflection;
        sourceType = source?.sourceType;
        removedIds = source?.removedIds;
        transformScope = source?.transformScope;
        members = source is null ? new(StringComparer.Ordinal) : new(source.members, StringComparer.Ordinal);
        if (source is null) childSchemas = [];
        else lock (source.childSchemas) childSchemas = new(source.childSchemas);
        if (source is not null)
        {
            foreach (var pair in source.placedChildren) placedChildren.Add(pair.Key, pair.Value);
            foreach (var pair in source.placedMembers) placedMembers.Add(pair.Key, pair.Value);
        }
        CopyRulesFrom(source);
    }

    internal object Family => family;
    private DefinitionLookup? lookup;

    private sealed class ResolvedDefinition(E.FieldDefinition definition, E.FieldDefinition[] declarations)
    {
        internal E.FieldDefinition Field => definition;
        internal E.FieldDefinition[] Declarations => declarations;
    }

    // Cache only paths still owned by live handles or placements. Recursive
    // exploration must not accumulate an unbounded dictionary of path strings.
    private sealed class DefinitionLookup(object catalog,
        ConditionalWeakTable<DefinitionPath, ResolvedDefinition>.CreateValueCallback resolve)
    {
        internal object Catalog => catalog;
        // Metadata may retain this token without retaining the catalog,
        // context, getters or unrelated declarations.
        internal object MetadataIdentity { get; } = new();
        private readonly ConditionalWeakTable<DefinitionPath, ResolvedDefinition> paths = new();
        internal ResolvedDefinition Resolve(DefinitionPath path) => paths.GetValue(path, resolve);
    }

    internal void Register(string id, Type type, object? childSchema = null, DefinitionContext? child = null, bool repeated = false)
    {
        members.Add(id, new(type, childSchema, child, repeated));
        if (child is not null) ImportRules(id, child, repeated);
    }

    internal void RegisterSelf(string id, Type type) => members.Add(id, new(type, null, this, true, true));
    internal void AttachOwner(object owner) => ownerSchema ??= owner;
    internal StructureSchema<T> Owner<T>() => ownerSchema as StructureSchema<T>
        ?? throw new InvalidOperationException("Use the recursive handle after its definition is complete.");

    private sealed record DefinitionMember(Type Type, object? StructureSchema, DefinitionContext? Context, bool Repeated, bool Self = false);

    internal StructureSchema<TChild> ChildSchema<TChild>(DefinitionPath path, Func<StructureSchema<TChild>> create)
    {
        if (placedChildren.TryGetValue(PathKey(path), out var placed))
            return placed as StructureSchema<TChild> ?? throw new ArgumentException("The declared child type does not match.");
        var current = this;
        DefinitionMember? registered = null;
        for (int i = 0; i < path.Steps.Length; i++)
        {
            if (path.Steps[i] is not { } name ||
                !(placedMembers.TryGetValue(PathKey(new(path.Steps[..(i + 1)])), out registered) ||
                  current.members.TryGetValue(name, out registered)))
            {
                registered = null;
                break;
            }
            if (i + 1 < path.Steps.Length)
            {
                // A null step enters the element definition. Follow the current placement so a
                // handle created before Transform cannot restore a removed ID.
                if (registered.Repeated && path.Steps[i + 1] is null) i++;
                if (registered.Context is null)
                {
                    registered = null;
                    break;
                }
                if (!registered.Self) current = registered.Context;
            }
        }
        if (registered?.Self == true)
            return current.ownerSchema as StructureSchema<TChild> ?? throw new ArgumentException("The recursive child type does not match.");
        if (registered?.StructureSchema is StructureSchema<TChild> schema) return schema;
        var reference = Find(path).Reference;
        lock (childSchemas)
        {
            if (childSchemas.TryGetValue(reference, out var cached))
                return cached as StructureSchema<TChild> ?? throw new ArgumentException("The declared child type does not match.");
            var created = create();
            childSchemas.Add(reference, created);
            return created;
        }
    }

    [RequiresUnreferencedCode("Reflection schemas require public member and attribute metadata.")]
    internal Type DeclaredType(DefinitionPath path)
    {
        var type = sourceType ?? throw new InvalidOperationException("The definition is not complete.");
        DefinitionContext? current = this;
        for (int i = 0; i < path.Steps.Length; i++)
        {
            var step = path.Steps[i];
            if (step is null) throw new ArgumentException("Select an element before traversing its members.");
            if (placedMembers.TryGetValue(PathKey(new(path.Steps[..(i + 1)])), out var member) ||
                current?.members.TryGetValue(step, out member) == true)
            {
                type = member.Type;
                current = member.Repeated ? null : member.Context;
                continue;
            }
            if (current is { reflection: false }) throw new ArgumentException("Unknown field path: " + path.Display);
            var descriptor = E.ReflectionDescriptor.Get(Nullable.GetUnderlyingType(type) ?? type);
            var found = descriptor.Members.SingleOrDefault(m => m.Id == step)
                ?? throw new ArgumentException("Unknown field path: " + path.Display);
            type = found.ValueType;
            current = null;
        }
        return type;
    }

    internal void Attach<T>(E.FieldCatalog<T> catalog)
    {
        if (ReferenceEquals(Volatile.Read(ref lookup)?.Catalog, catalog)) return;
        sourceType ??= typeof(T);
        Volatile.Write(ref lookup, CreateLookup(catalog));
    }

    private static DefinitionLookup CreateLookup<T>(E.FieldCatalog<T> catalog)
        => new(catalog, path =>
        {
            E.FieldReference? parent = null;
            E.FieldDefinition? current = null;
            if (path.Steps.Length == 0)
            {
                var root = new E.FieldReference(catalog.Id, new("auto:"));
                return catalog.TryGetField(root, out var value) ? new(value, [])
                    : throw new ArgumentException("The object root is not a scalar or repeated field.");
            }
            if (path.Steps[0] is null)
            {
                var root = new E.FieldReference(catalog.Id, new("auto:"));
                if (!catalog.TryGetField(root, out current) || current.Repetition is null)
                    throw new ArgumentException("Expected a repeated root field.");
                parent = current.Reference;
            }
            var declarations = new E.FieldDefinition[path.Steps.Length];
            for (var index = 0; index < path.Steps.Length; index++)
            {
                var step = path.Steps[index];
                var children = catalog.GetChildren(parent);
                if (step is null)
                {
                    if (current?.Repetition is not { } repetition)
                        throw new ArgumentException("Expected a repeated field before selecting an element.");
                    // Catalog children are key then value for maps, and one
                    // element definition for every other repeated kind.
                    current = (repetition.Kind == E.GroupKind.Map ? children.Skip(1) : children).SingleOrDefault();
                }
                else current = children.SingleOrDefault(f => f.MemberId == step);
                if (current is null)
                    throw new ArgumentException("Unknown field path: " + path.Display);
                declarations[index] = current;
                parent = current.Reference;
            }
            return new(current!, declarations);
        });

    internal E.FieldDefinition Find(DefinitionPath path)
        => Resolve(path).Field;

    internal ReadOnlySpan<E.FieldDefinition> Declarations(DefinitionPath path) => Resolve(path).Declarations;

    private ResolvedDefinition Resolve(DefinitionPath path)
        => (Volatile.Read(ref lookup) ?? throw new InvalidOperationException("The schema is not complete."))
            .Resolve(path);

    internal void RequireFamily(DefinitionContext other)
    {
        if (!ReferenceEquals(family, other.Family))
            throw new ArgumentException("The field belongs to a different schema.");
    }

    internal void RequireSamePath(DefinitionContext target, DefinitionPath path)
    {
        if (ReferenceEquals(this, target)) return;
        var source = Declarations(path);
        var destination = target.Declarations(path);
        for (int index = 0; index < source.Length; index++)
        {
            if (!source[index].SameDeclaration(destination[index]))
                throw new ArgumentException("The placement comes from a different declaration at this path.");
        }
    }
}

internal sealed class DefinitionPath(string?[] steps)
{
    internal string?[] Steps => steps;
    internal string Display => string.Join("/", steps.Select(s => s ?? "[]"));
    internal static DefinitionPath Members(string[] members)
    {
        ArgumentNullException.ThrowIfNull(members);
        foreach (var member in members) ArgumentException.ThrowIfNullOrWhiteSpace(member);
        return new([.. members]);
    }
    internal DefinitionPath Element() => new([.. steps, null]);
    internal DefinitionPath Concat(DefinitionPath suffix) => new([.. steps, .. suffix.Steps]);
}
