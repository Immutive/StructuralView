using System.Globalization;
using Immutive.StructuralView.Engine.Generated;

namespace Immutive.StructuralView.Engine;

/// <summary>同じ親の下で使うメンバー ID。表示名やカタログ全体で使う FieldId とは独立です。</summary>
internal sealed record MemberId
{
    /// <summary>自動 ID の一つの経路要素になるメンバー ID を指定します。</summary>
    public MemberId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        _ = FieldPathEncoding.Utf8.GetByteCount(value);
        Value = value;
    }

    /// <summary>経路用の符号化を行う前の名前です。</summary>
    public string Value { get; }
}

/// <summary>複数の親や繰り返しの要素で再利用できる型付きの項目定義です。</summary>
/// <remarks>入力値の評価結果は共有しません。各項目の自動 ID は親からの経路で決まります。</remarks>
internal sealed class FieldSchema<TSource>
{
    // Ordinary members are shared. Recursive edges must resolve against the new
    // definition after Extend, without re-running any user definition callback.
    private readonly GeneratedMember<TSource>[] members;
    private readonly Func<FieldSchema<TSource>, GeneratedMember<TSource>>[]? selfEdges;
    internal GeneratedSchema<TSource> Definition { get; }

    // 型付きの取得関数を項目とキーで共有した場合だけ、キーにも同じ値の表示名を使う。
    internal Func<object?, CultureInfo, string?>? KeyLabel<TKey>(Func<TSource, TKey> key)
    {
        foreach (var member in members)
            if (member is TypedGeneratedMember<TSource, TKey> && ReferenceEquals(member.Getter, key))
                return member.KeyFormatter;
        return null;
    }

    internal FieldSchema(GeneratedSchema<TSource> definition, GeneratedMember<TSource>[] members)
    {
        Definition = definition;
        this.members = members;
    }

    internal GeneratedMember<TSource> Member(string id)
        => members[MemberIndex(id)];

    private int MemberIndex(string id)
    {
        for (int i = 0; i < members.Length; i++)
            if (!members[i].IgnoredByDefault && members[i].DefinitionName == id) return i;
        throw new ArgumentException("Expected a member directly on the reusable definition.", nameof(id));
    }

    internal FieldSchema<TSource> WithKey<TElement, TKey>(FieldDefinition scope, FieldSchema<TElement> element,
        Func<TElement, TKey> key, IEqualityComparer<TKey> comparer, string? policyId,
        Func<object?, CultureInfo, string?>? formatter) where TKey : notnull
    {
        var original = scope.Member!;
        var index = MemberIndex(original.Id);
        var revised = members[index].WithKey(original with { KeySource = original },
            element, key, comparer, policyId, formatter);
        return new(this, index, revised);
    }

    internal FieldSchema<TSource> WithChild<TChild>(FieldDefinition scope, FieldSchema<TChild> child, out Type declaredType)
    {
        var name = scope.Member!;
        var index = MemberIndex(name.Id);
        var original = members[index];
        declaredType = original.DeclaredType;
        var revised = scope.Repetition is null && Nullable.GetUnderlyingType(declaredType) is null
            ? GeneratedMember<TSource>.Create(name, (Func<TSource, TChild>)original.Getter, () => child.Definition)
            : original.WithElement(name, child);
        return new(this, index, revised);
    }

    internal FieldSchema<TSource> Without(string id) => new(this, MemberIndex(id), null);

    private FieldSchema(FieldSchema<TSource> original, int index, GeneratedMember<TSource>? replacement)
    {
        if (replacement is null)
        {
            var source = original.members.AsSpan();
            members = [.. source[..index], .. source[(index + 1)..]];
        }
        else
        {
            members = (GeneratedMember<TSource>[])original.members.Clone();
            members[index] = replacement;
        }
        selfEdges = original.selfEdges;
        Definition = BindDefinition(original.Definition.InlineDefinition);
    }

    private FieldSchema(Action<Builder> define, FieldSchema<TSource>? existing, bool keepChildren = false)
    {
        ArgumentNullException.ThrowIfNull(define);
        Builder? builder = null;
        var inherited = existing?.members;
        var recursive = existing?.selfEdges;
        if (keepChildren && existing is not null && recursive is not null)
        {
            // Freeze inherited edges on the original, keeping any new RepeatSelf
            // edges relative to the new definition. Never replay a user callback.
            inherited = [.. existing.members, .. recursive.Select(bind => bind(existing))];
            recursive = null;
        }
        members = FieldCatalog<TSource>.Builder.BuildMembers(fields => define(builder = new(fields)), inherited);
        selfEdges = builder!.SelfEdges is { } added ? [.. recursive ?? [], .. added] : recursive;
        Definition = BindDefinition(existing?.Definition.InlineDefinition ?? true);
    }

    private GeneratedSchema<TSource> BindDefinition(bool inline)
    {
        var bound = selfEdges is null ? members : members.Concat(selfEdges.Select(bind => bind(this)))
            .OrderBy(member => member.DefinitionName, StringComparer.Ordinal).ToArray();
        string? previous = null;
        foreach (var member in bound)
        {
            if (member.IgnoredByDefault) continue;
            var name = member.DefinitionName;
            if (name == previous)
                throw new ArgumentException($"Duplicate field name: {name}", "define");
            previous = name;
        }
        return selfEdges is null && inline ? GeneratedSchema<TSource>.DefinedObject(bound)
            : GeneratedSchema<TSource>.Object(bound);
    }

    /// <summary>定義を一度だけ構築します。Getter は入力を読むときに実行します。</summary>
    public static FieldSchema<TSource> Define(Action<Builder> define) => new(define, null);

    /// <summary>定義に従って一つの入力を遅延評価するツリーを取得します。</summary>
    /// <remarks>取得した値はこの結果の中で共有します。利用を終えるまで入力を変更しないでください。</remarks>
    public StructureNode InspectStructure(TSource value, StructureConfiguration? options = null)
        => Definition.InspectStructure(value, options);

    /// <summary>同じ定義を左右の入力に適用し、両側のツリーと差分を返します。</summary>
    public Comparison CompareStructure(TSource before, TSource after, StructureConfiguration? options = null)
        => Definition.CompareStructure(before, after, options);

    /// <summary>全体を読み終えたら true、受け手が停止したら false を返します。</summary>
    /// <remarks>通知した値は保持しません。中断や例外までに行った処理は取り消しません。</remarks>
    public bool VisitStructure<TVisitor>(TSource input, TVisitor visitor,
        StructureConfiguration? options = null) where TVisitor : class, IValueVisitor
    {
        ArgumentNullException.ThrowIfNull(visitor);
        return StructureVisits.Walk(InspectStructure(input, options), StructurePath.Root, visitor);
    }

    /// <summary>すべての差分を処理したら true、受け手が停止したら false を返します。</summary>
    /// <remarks>Changes と同じ順序で通知し、中断や例外までの処理は取り消しません。</remarks>
    public bool VisitChanges<TVisitor>(TSource before, TSource after, TVisitor visitor,
        StructureConfiguration? options = null) where TVisitor : class, IChangeVisitor
    {
        ArgumentNullException.ThrowIfNull(visitor);
        return CompareStructure(before, after, options).Visit(visitor);
    }

    /// <summary>構造体の受け手を走査単位でコピーし、中断や例外の場合も終了時に書き戻します。</summary>
    public bool VisitStructure<TVisitor>(TSource input, ref TVisitor visitor, StructureConfiguration? options = null)
        where TVisitor : struct, IValueVisitor
    {
        var adapter = new ValueAdapter<TVisitor>(visitor);
        try { return VisitStructure(input, adapter, options); }
        finally { visitor = adapter.Sink; }
    }

    /// <summary>構造体の受け手を比較単位でコピーし、中断や例外の場合も終了時に書き戻します。</summary>
    public bool VisitChanges<TVisitor>(TSource before, TSource after, ref TVisitor visitor, StructureConfiguration? options = null)
        where TVisitor : struct, IChangeVisitor
    {
        var adapter = new ChangeAdapter<TVisitor>(visitor);
        try { return VisitChanges(before, after, adapter, options); }
        finally { visitor = adapter.Sink; }
    }

    /// <summary>この定義に名前空間を割り当て、入力を読まずに項目を選べるカタログを作成します。</summary>
    /// <remarks>保存した選択を復元するときは、同じ用途に同じ ID を使ってください。</remarks>
    public FieldCatalog<TSource> CreateFieldCatalog(CatalogId id, StructureConfiguration? options = null)
        // Reserve the cached template for the fixed ID supplied by the generator.
        => Definition.BuildCatalog(id, options);

    /// <summary>項目を追加した新しい定義を返します。元の定義や作成済みのカタログには影響しません。</summary>
    /// <exception cref="ArgumentException">同じ親の中で項目名が重複しています。</exception>
    public FieldSchema<TSource> Extend(Action<Builder> define) => new(define, this);
    internal FieldSchema<TSource> ExtendRoot(Action<Builder> define) => new(define, this, keepChildren: true);

    /// <summary>スキーマとカタログの両方で使える、単一値の登録先です。</summary>
    /// <remarks>登録は構築時のコールバック内で行います。</remarks>
    public abstract class ScalarBuilder
    {
        internal ScalarBuilder() { }

        /// <summary>入力から取得または計算した単一値を登録します。</summary>
        public abstract void Scalar<TValue>(MemberId memberId, Func<TSource, TValue> getter,
            Func<CultureInfo, string?>? label = null);
    }

    /// <summary>同じ親の下で一意のメンバー ID を指定して項目を登録します。</summary>
    public sealed class Builder : ScalarBuilder
    {
        private readonly FieldCatalog<TSource>.Builder fields;
        internal Builder(FieldCatalog<TSource>.Builder fields) => this.fields = fields;

        /// <inheritdoc/>
        public override void Scalar<TValue>(MemberId memberId, Func<TSource, TValue> getter,
            Func<CultureInfo, string?>? label = null)
            => Add(memberId, getter, GeneratedSchema<TValue>.Scalar(null, null, null), label);

        internal void ConfiguredScalar<TValue>(MemberId memberId, Func<TSource, TValue> getter,
            Func<CultureInfo, string?>? label, IEqualityComparer<TValue>? comparer,
            Func<TValue, CultureInfo, string?>? format, string? policyId, int? order,
            Func<TValue, CultureInfo, string?>? valueLabel)
            => Add(memberId, getter, GeneratedSchema<TValue>.ConfiguredScalar(comparer, format, policyId, valueLabel), label, order);

        /// <summary>子の定義を配置します。</summary>
        public void Group<TGroup>(MemberId memberId, Func<TSource, TGroup> getter, FieldSchema<TGroup> schema,
            Func<CultureInfo, string?>? label = null, int? order = null)
        {
            ArgumentNullException.ThrowIfNull(schema);
            Add(memberId, getter, schema.Definition, label, order);
        }

        internal void NullableGroup<TGroup>(MemberId id, Func<TSource, TGroup?> read, FieldSchema<TGroup> schema,
            Func<CultureInfo, string?>? label, int? order) where TGroup : struct
            => Add(id, read, GeneratedSchemaFactory.Nullable(() => schema.Definition), label, order);

        /// <summary>元の位置で照合する繰り返しを登録します。</summary>
        public void Repeat<TElement>(MemberId memberId, Func<TSource, IReadOnlyList<TElement>?> getter,
            FieldSchema<TElement> schema, Func<CultureInfo, string?>? label = null, int? order = null)
        {
            ArgumentNullException.ThrowIfNull(schema);
            Add(memberId, getter, schema.AsSequence(), label, order);
        }

        internal void RepeatValues<TCollection, TElement>(MemberId memberId, Func<TSource, TCollection> getter,
            GeneratedSchema<TElement> element, Func<CultureInfo, string?>? label, int? order)
            where TCollection : IReadOnlyList<TElement>?
            => Add(memberId, getter, GeneratedSchemaFactory.Sequence<TCollection, TElement>(static x => x!, () => element),
                label, order);

        internal void Map<TCollection, TKey, TValue>(MemberId memberId, Func<TSource, TCollection> getter,
            GeneratedSchema<TValue> element, Func<CultureInfo, string?>? label, int? order,
            Func<TKey, CultureInfo, string?>? keyLabel) where TCollection : IReadOnlyDictionary<TKey, TValue>? where TKey : notnull
            => Add(memberId, getter, GeneratedSchemaFactory.Map<TCollection, TKey, TValue>(static x => x!, () => element,
                keyLabel is null ? null : (key, culture) => keyLabel((TKey)key!, culture), null), label, order);

        internal void Set<TCollection, TElement>(MemberId memberId, Func<TSource, TCollection> getter,
            GeneratedSchema<TElement> element, Func<CultureInfo, string?>? label, int? order)
            where TCollection : IReadOnlySet<TElement>?
            => Add(memberId, getter, GeneratedSchemaFactory.Set<TCollection, TElement>(static x => x!, () => element,
                element.ValueLabel, null), label, order);

        /// <summary>一意なキーで照合する繰り返しを登録します。</summary>
        public void Repeat<TElement, TKey>(MemberId memberId, Func<TSource, IReadOnlyList<TElement>?> getter,
            Func<TElement, TKey> key, FieldSchema<TElement> schema, IEqualityComparer<TKey>? comparer = null,
            string? policyId = null, Func<CultureInfo, string?>? label = null, int? order = null) where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(schema);
            Add(memberId, getter, schema.AsKeyedSequence(key, comparer, policyId), label, order);
        }

        internal List<Func<FieldSchema<TSource>, GeneratedMember<TSource>>>? SelfEdges { get; private set; }

        /// <summary>同じ定義を子要素に再帰的に適用します。同じ親の中で一意なキーを指定してください。</summary>
        /// <remarks>Extend で追加した項目は子孫にも適用されます。入力が祖先を参照している場合、該当箇所の評価時に循環を検出します。</remarks>
        public void RepeatSelf<TKey>(MemberId memberId, Func<TSource, IReadOnlyList<TSource>?> getter,
            Func<TSource, TKey> key, IEqualityComparer<TKey>? comparer = null,
            string? policyId = null, Func<CultureInfo, string?>? label = null, int? order = null) where TKey : notnull
        {
            fields.RequireOpen();
            ArgumentNullException.ThrowIfNull(memberId);
            ArgumentNullException.ThrowIfNull(getter);
            ArgumentNullException.ThrowIfNull(key);
            var name = new PathSegment.Member(memberId.Value, label: label,
                projectionDefaults: order is null ? null : new(Order: order), presentationOwner: typeof(TSource));
            (SelfEdges ??= []).Add(owner =>
            {
                var sequence = owner.AsKeyedSequence(key, comparer, policyId);
                return GeneratedMember<TSource>.Create(name, getter, () => sequence);
            });
        }

        private void Add<TValue>(MemberId memberId, Func<TSource, TValue> getter, GeneratedSchema<TValue> schema,
            Func<CultureInfo, string?>? label, int? order = null)
        {
            ArgumentNullException.ThrowIfNull(memberId);
            fields.Register(memberId.Value, getter, schema, label,
                projectionDefaults: order is null ? null : new(Order: order));
        }
    }
}
