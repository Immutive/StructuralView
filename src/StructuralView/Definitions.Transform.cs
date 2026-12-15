using System.Collections.Immutable;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

public sealed partial class StructureSchema<T>
{
    /// <summary>直下の単一値を定義から除外した新しいスキーマを返します。</summary>
    /// <remarks>
    /// 除外した ID は同じ階層で再登録できません。キーを兼ねる項目を値から除外しても、
    /// そのキーは照合と行の識別に使われます。選択より前に変換してください。
    /// </remarks>
    public StructureSchema<T> Without<TValue>(StructureField<T, TValue> field)
    {
        ArgumentNullException.ThrowIfNull(field);
        var original = TransformableSchema();
        field.Validate(context);
        if (field.Path.Steps is not [string id])
            throw new ArgumentException("Use a scalar directly on this schema.", nameof(field));
        var next = new DefinitionContext(context.Family, source: context);
        next.RemoveScalar(id, field.Path);
        return FromSchema(Id, original.Without(id), next);
    }

    /// <summary>直下のグループの定義をこの配置だけで変換します。</summary>
    /// <remarks>変換は定義構築時に一度呼ばれます。渡されたスキーマから派生させ、Select は後で行います。</remarks>
    public StructureSchema<T> Transform<TGroup>(StructureGroup<T, TGroup> group,
        Func<StructureSchema<TGroup>, StructureSchema<TGroup>> transform)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(transform);
        var original = TransformableSchema();
        group.Placement.Validate(context);
        var path = group.Placement.Prefix;
        if (path.Steps.Length != 1 || group.Placement.HasRowSelectors)
            throw new ArgumentException("Use a group directly on this schema.", nameof(group));
        return TransformChild(original, context.Find(path), path, group.Definition, transform);
    }

    /// <summary>直下の繰り返しの照合規則を維持し、この配置の要素定義だけを変換します。</summary>
    /// <remarks>対象はオブジェクトの列と、値がオブジェクトの辞書です。渡されたスキーマから派生させ、Select は後で行います。</remarks>
    public StructureSchema<T> Transform<TElement>(StructureRepeat<T, TElement> repeat,
        Func<StructureSchema<TElement>, StructureSchema<TElement>> transform)
    {
        ArgumentNullException.ThrowIfNull(repeat);
        ArgumentNullException.ThrowIfNull(transform);
        var original = TransformableSchema();
        var scope = repeat.Validate(context);
        if (repeat.Path.Steps.Length != 1 || repeat.OuterSelectors.Length != 0 ||
            scope.Repetition?.Kind is not (E.GroupKind.Sequence or E.GroupKind.KeyedSequence or E.GroupKind.Map) ||
            context.Find(repeat.Path.Element()).Kind != E.FieldKind.Group)
            throw new ArgumentException("Use an object sequence or a dictionary of objects directly on this schema.", nameof(repeat));
        if (context.IsSelf(scope.MemberId!))
            throw new NotSupportedException("Transform the recursive schema itself, not its self-reference.");
        return TransformChild(original, scope, repeat.Path, repeat.Element, transform);
    }

    private StructureSchema<T> TransformChild<TChild>(E.FieldSchema<T> original, E.FieldDefinition scope,
        DefinitionPath path, StructureSchema<TChild> fallback,
        Func<StructureSchema<TChild>, StructureSchema<TChild>> transform)
    {
        var existing = context.ChildSchema(path, () => fallback);
        var prefix = scope.Repetition is null ? path : path.Element();
        var local = context.ForTransform(prefix, existing.Context);
        var input = existing.WithCatalog(existing.Catalog, local);
        var result = transform(input);
        if (result is null || !result.Context.DerivedFrom(local))
            throw new ArgumentException("Return a schema derived from the supplied definition.", nameof(transform));
        if (ReferenceEquals(result, input)) return this;
        var revised = original.WithChild(scope, result.ReusableSchema(), out var declaredType);
        var next = new DefinitionContext(context.Family, source: context);
        next.ReplaceChild(prefix, result, declaredType);
        return FromSchema(Id, revised, next);
    }

    private E.FieldSchema<T> TransformableSchema()
    {
        var original = ReusableSchema();
        if (context.IsReflected && IsRecursive)
            throw new NotSupportedException("Transforming recursive reflection schemas is not supported.");
        return original;
    }
}

internal sealed partial class DefinitionContext
{
    // 保存済みの選択は取得関数を持たない。同じ経路の別項目へ誤って復元しないようにする。
    private ImmutableHashSet<string>? removedIds;
    internal bool IsReflected => reflection;
    internal bool IsSelf(string id) => members.TryGetValue(id, out var member) && member.Self;

    // 変換前の別の枝を返すと、除外済み ID や配置固有の規則が失われる。
    // 変換単位の印だけを引き継ぎ、過去の定義全体は保持しない。
    private object? transformScope;
    internal bool DerivedFrom(DefinitionContext source) => ReferenceEquals(transformScope, source.transformScope);

    internal DefinitionContext ForTransform(DefinitionPath prefix, DefinitionContext child)
    {
        var local = new DefinitionContext(child.Family, source: child) { transformScope = new() };
        foreach (var rule in fieldRules.Values)
        {
            if (!rule.Path.Steps.AsSpan().StartsWith(prefix.Steps)) continue;
            var path = new DefinitionPath(rule.Path.Steps[prefix.Steps.Length..]);
            local.fieldRules[RuleKey(path)] = rule.At(path);
        }
        return local;
    }

    internal void ReplaceChild<TChild>(DefinitionPath prefix, StructureSchema<TChild> child, Type declaredType)
    {
        var id = prefix.Steps[0]!;
        var repeated = prefix.Steps.Length == 2;
        members[id] = new(declaredType, child, child.Context, repeated);
        foreach (var entry in fieldRules)
            if (entry.Value.Path.Steps.AsSpan().StartsWith(prefix.Steps)) fieldRules.Remove(entry.Key);
        ImportRules(prefix, child.Context);
    }

    internal void RemoveScalar(string id, DefinitionPath path)
    {
        members.Remove(id);
        fieldRules.Remove(RuleKey(path));
        removedIds = (removedIds ?? ImmutableHashSet<string>.Empty).Add(id);
    }

    // 登録後に検査すると、呼び出し元が例外を処理した場合に項目だけが残ってしまう。
    internal E.MemberId NewMember(string id)
    {
        var member = new E.MemberId(id);
        RequireAvailable(id);
        return member;
    }

    internal void RequireAvailable(DefinitionContext additions)
    {
        foreach (var id in additions.members.Keys) RequireAvailable(id);
    }

    private void RequireAvailable(string id)
    {
        if (removedIds?.Contains(id) == true)
            throw new ArgumentException("Cannot reuse a removed member ID: " + id, nameof(id));
    }
}
