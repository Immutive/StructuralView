using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

public sealed partial class StructureSchema<T>
{
    /// <summary>入力変換を追加したスキーマを返します。変換は値が必要になったときに一度だけ実行されます。</summary>
    /// <remarks>項目のIDと表示規則は維持します。選択済みの場合は先に完全なスキーマを変換してください。</remarks>
    public StructureSchema<TInput> MapSource<TInput>(Func<TInput, T> map)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(map);
        var mapped = Catalog.MapSource(map);
        var mappedContext = new DefinitionContext(new object(), source: context);
        return StructureSchema<TInput>.FromCatalog(mapped, mappedContext);
    }

    internal static StructureSchema<T> FromCatalog(E.FieldCatalog<T> catalog, DefinitionContext context)
        => new(catalog, context, null, catalog.InspectStructure, catalog.CompareStructure);

    /// <summary>既存スキーマのルートへ、独立した識別子を持つ項目を追加します。</summary>
    /// <remarks>追加の定義コールバックは一度だけ実行します。入力は読みません。</remarks>
    public StructureSchema<T> Extend(string additionId, Action<StructureBuilder<T>> define)
    {
        RequireComplete();
        ArgumentException.ThrowIfNullOrWhiteSpace(additionId);
        ArgumentNullException.ThrowIfNull(define);
        var next = new DefinitionContext(context.Family, source: context);
        var extraContext = new DefinitionContext(context.Family);
        var schema = E.FieldSchema<T>.Define(builder => define(new(builder, extraContext, next)));
        var extra = FromSchema(additionId, schema, extraContext);
        RequireDistinctMembers(Catalog.GetChildren(), extra.Catalog.GetChildren());
        next.IncludeMembers(extraContext);
        next.ImportRules(DefinitionPath.Members([]), extraContext);
        return FromCatalog(Catalog.Extend(extra.Catalog, static value => value), next);
    }

    /// <summary>指定した繰り返しの各要素へ、計算項目や子グループを追加します。</summary>
    /// <remarks>選択条件付きの配置は指定できません。入れ子では外側をAllで指定します。既存の要素とキーを共有し、追加項目を読むまでGetterを呼びません。</remarks>
    public StructureSchema<T> Extend<TElement>(StructureRepeat<T, TElement> repeat, string additionId,
        Action<StructureBuilder<TElement>> define)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(repeat);
        ArgumentException.ThrowIfNullOrWhiteSpace(additionId);
        ArgumentNullException.ThrowIfNull(define);
        repeat.Validate(context);
        if (repeat.OuterSelectors.Any(selector => !selector.SelectsAll))
            throw new ArgumentException("Extend an unbound repeat or use All for every outer repeat.", nameof(repeat));
        var scope = context.Find(repeat.Path);
        var element = Catalog.GetChildren(scope.Reference).SingleOrDefault(field => field.Kind == E.FieldKind.Group)
            ?? throw new ArgumentException("Extend requires object elements.", nameof(repeat));
        var existing = context.ChildSchema(repeat.Path, () => repeat.Element);
        var extraContext = new DefinitionContext(existing.Context.Family);
        var schema = E.FieldSchema<TElement>.Define(builder => define(new(builder, extraContext)));
        var extra = StructureSchema<TElement>.FromSchema(additionId, schema, extraContext);
        RequireDistinctMembers(Catalog.GetChildren(element.Reference), extra.Catalog.GetChildren());
        var next = new DefinitionContext(context.Family, source: context);
        next.ImportRules(repeat.Path.Element(), extraContext);
        var childContext = new DefinitionContext(existing.Context.Family, source: existing.Context);
        childContext.IncludeMembers(extraContext);
        childContext.ImportRules(DefinitionPath.Members([]), extraContext);
        var child = StructureSchema<TElement>.FromCatalog(
            existing.Catalog.Extend(extra.Catalog, static value => value), childContext);
        next.SetChildSchema(repeat.Path, child);
        return FromCatalog(Catalog.Extend<TElement, TElement>(scope.Reference, extra.Catalog, static value => value), next);
    }

    /// <summary>繰り返しの外にあるグループへ、入力ルートから計算する項目を追加します。</summary>
    /// <remarks>Getterにはこのスキーマの入力ルートが渡ります。親グループがnullの場合、追加項目は評価しません。返されたフィールドはそのままSelectできます。</remarks>
    public StructureSchema<T> Extend<TGroup>(StructureGroup<T, TGroup> group, string additionId,
        Action<StructureBuilder<T>> define)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(group);
        ArgumentException.ThrowIfNullOrWhiteSpace(additionId);
        ArgumentNullException.ThrowIfNull(define);
        group.Placement.Validate(context);
        if (group.Placement.HasRowSelectors || group.Placement.Prefix.Steps.Contains(null))
            throw new ArgumentException("Use a repeated element schema to extend groups inside rows.", nameof(group));
        var parent = context.Find(group.Placement.Prefix);
        var next = new DefinitionContext(context.Family, source: context);
        var extraContext = new DefinitionContext(context.Family);
        var schema = E.FieldSchema<T>.Define(builder => define(new(builder, extraContext, next, group.Placement.Prefix)));
        var extra = FromSchema(additionId, schema, extraContext);
        RequireDistinctMembers(Catalog.GetChildren(parent.Reference), extra.Catalog.GetChildren());
        var existing = context.ChildSchema(group.Placement.Prefix, () => group.Definition);
        existing.Context.RequireAvailable(extraContext);
        next.ImportPlacementMembers(group.Placement.Prefix, extraContext);
        next.ImportRules(group.Placement.Prefix, extraContext);
        return FromCatalog(Catalog.ExtendGroupCatalog(parent.Reference, extra.Catalog), next);
    }

    private static void RequireDistinctMembers(IEnumerable<E.FieldDefinition> existing,
        IEnumerable<E.FieldDefinition> additions)
    {
        var names = existing.Select(field => field.MemberId).ToHashSet(StringComparer.Ordinal);
        var added = additions.ToArray();
        if (added.Length == 0) throw new ArgumentException("Add at least one field.");
        foreach (var field in added)
            if (!names.Add(field.MemberId)) throw new ArgumentException("Duplicate member at this placement: " + field.MemberId);
    }
}

internal sealed partial class DefinitionContext
{
    private readonly Dictionary<string, object> placedChildren = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DefinitionMember> placedMembers = new(StringComparer.Ordinal);

    internal void IncludeMembers(DefinitionContext extra)
    {
        RequireAvailable(extra);
        foreach (var pair in extra.members) members.Add(pair.Key, pair.Value);
    }

    internal void SetChildSchema<T>(DefinitionPath path, StructureSchema<T> child)
        => placedChildren[PathKey(path)] = child;

    internal void ImportPlacementMembers(DefinitionPath prefix, DefinitionContext extra)
    {
        foreach (var pair in extra.members)
            placedMembers.Add(PathKey(prefix.Concat(DefinitionPath.Members([pair.Key]))), pair.Value);
    }

    private static string PathKey(DefinitionPath path)
        => string.Concat(path.Steps.Select(step => step is null ? "e;" : $"m{step.Length}:{step};"));
}
