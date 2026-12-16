using System.Globalization;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

public sealed partial class StructureSchema<T>
{
    /// <summary>元の定義の中で宣言型が TItem のオブジェクトすべてに単一値を追加します。</summary>
    /// <remarks>再帰する子孫も含みます。独立した ID で合成した別の定義には広げません。</remarks>
    public StructureSchema<T> ExtendAll<TItem>(string additionId, Action<StructureScalarBuilder<TItem>> define)
        => AddFields(null, additionId, define);

    /// <summary>指定した定義を共有しているすべての配置に単一値を追加します。</summary>
    /// <remarks>元のスキーマのグループの Definition や繰り返しの Element を指定できます。</remarks>
    public StructureSchema<T> ExtendShared<TItem>(StructureSchema<TItem> definition,
        string additionId, Action<StructureScalarBuilder<TItem>> define)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return AddFields(definition.ReusableSchema(), additionId, define);
    }

    private StructureSchema<T> AddFields<TItem>(E.FieldSchema<TItem>? definition, string additionId,
        Action<StructureScalarBuilder<TItem>> define)
    {
        RequireComplete();
        ArgumentException.ThrowIfNullOrWhiteSpace(additionId);
        ArgumentNullException.ThrowIfNull(define);
        var next = new DefinitionContext(context.Family, source: context);
        var catalog = Catalog.AddScalars(definition, new(additionId), batch => define(new(batch, next)));
        return FromCatalog(catalog, next);
    }
}

/// <summary>同じ範囲へまとめて追加する単一値を定義します。</summary>
public sealed class StructureScalarBuilder<T>
{
    private readonly E.CatalogAddition.Batch<T> batch;
    private readonly DefinitionContext context;
    internal StructureScalarBuilder(E.CatalogAddition.Batch<T> batch, DefinitionContext context)
        => (this.batch, this.context) = (batch, context);

    /// <summary>追加する項目を登録します。値の取得は入力の評価まで行いません。</summary>
    /// <remarks>単位、計算規則、比較規則、意味の ID は対象となるすべての配置で共通です。</remarks>
    public StructureAddedField<T, TValue> Scalar<TValue>(string id, Func<T, TValue> read,
        Func<CultureInfo, string?>? label = null, StructureFieldContract? contract = null)
    {
        var member = batch.Add(new(id), read, label, contract?.ComparisonId);
        context.RegisterAddition(batch.Owner, member, contract);
        return new(member);
    }
}

/// <summary>一括追加した項目です。グループや繰り返しの Get で配置を指定して選べます。</summary>
public sealed class StructureAddedField<T, TValue> : StructureSelection<T>
{
    internal E.PathSegment.Member Member { get; }
    internal DefinitionPath Path { get; }
    internal StructureAddedField(E.PathSegment.Member member)
        => (Member, Path) = (member, new([member.Id]));

    internal override E.FieldSelection Bind(DefinitionContext target)
    {
        var field = target.Find(Path);
        if (!ReferenceEquals(field.Member, Member))
            throw new ArgumentException("The added field does not belong to this root.");
        return new(typeof(TValue), field.Reference);
    }
}
