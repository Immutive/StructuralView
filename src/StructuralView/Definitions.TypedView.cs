namespace Immutive.StructuralView;

/// <summary>追加した計算モデルの直下の値を、元の型から選べる項目に変換します。</summary>
public sealed class StructureViewFields<TItem, TView>
{
    private readonly StructureSchema<TView> view;
    internal StructureViewFields(StructureSchema<TView> view) => this.view = view;

    /// <summary>計算モデル直下の単一値を選びます。</summary>
    public StructureAddedField<TItem, TValue> Get<TValue>(StructureField<TView, TValue> field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (field.Path.Steps.Length != 1) throw new ArgumentException("Expected a direct field.", nameof(field));
        return new(field.Validate(view.Context).Member!);
    }
}

public sealed partial class StructureSchema<T>
{
    /// <summary>計算モデルをルートに追加します。</summary>
    public StructureSchema<T> Extend<TView>(StructureSchema<TView> view, Func<T, TView> map,
        out StructureViewFields<T, TView> fields)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(view);
        var extra = view.MapSource(map);
        extra.Context.RequireDistinctMembers(Catalog.GetChildren());
        var next = new DefinitionContext(context.Family, source: context);
        next.IncludeMembers(extra.Context);
        next.ImportRules(DefinitionPath.Members([]), extra.Context);
        fields = new(view);
        return FromCatalog(Catalog.AttachObject(null, extra.Catalog), next);
    }

    /// <summary>繰り返しの要素ごとに計算モデルを追加します。</summary>
    public StructureSchema<T> Extend<TItem, TView>(StructureRepeat<T, TItem> repeat, StructureSchema<TView> view,
        Func<TItem, TView> map, out StructureViewFields<TItem, TView> fields)
    {
        RequireComplete();
        ArgumentNullException.ThrowIfNull(repeat);
        ArgumentNullException.ThrowIfNull(view);
        repeat.Validate(context);
        if (repeat.OuterSelectors.Any(s => !s.SelectsAll))
            throw new ArgumentException("Expected an unbound repeat.", nameof(repeat));
        var scope = context.Find(repeat.Path);
        var element = Catalog.GetChildren(scope.Reference).SingleOrDefault(f => f.Kind == Engine.FieldKind.Group)
            ?? throw new ArgumentException("Expected object elements.", nameof(repeat));
        var existing = context.ChildSchema(repeat.Path, () => repeat.Element);
        var child = existing.Extend(view, map, out fields);
        var next = new DefinitionContext(context.Family, source: context);
        next.ImportRules(repeat.Path.Element(), view.Context);
        next.SetChildSchema(repeat.Path, child);
        return FromCatalog(Catalog.AttachElements(scope, element, view.MapSource(map).Catalog), next);
    }
}
