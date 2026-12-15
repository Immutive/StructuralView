using System.Globalization;
using Immutive.StructuralView.Engine.Generated;

namespace Immutive.StructuralView.Engine;

internal sealed partial class FieldCatalog<TSource>
{
    /// <summary>入力を読まずに、型付きの取得規則から不変のカタログを構築します。</summary>
    /// <remarks>構築時に define を一度呼び出します。各 ID は階層をまたいで一意にしてください。</remarks>
    public static FieldCatalog<TSource> Define(CatalogId id, Action<Builder> define)
    {
        ArgumentNullException.ThrowIfNull(id);
        var schema = Builder.Bind(define);
        return schema.CreateFieldCatalog(id);
    }

    /// <summary>動的な論理構造の一階層に、値、グループ、繰り返しを登録します。</summary>
    /// <remarks>構築用のコールバック内でのみ使用します。登録した関数は同じ入力に対して安定した値を返す必要があります。</remarks>
    public sealed class Builder
    {
        private readonly List<GeneratedMember<TSource>> members = [];
        private bool closed;

        private Builder() { }

        internal static GeneratedSchema<TSource> Bind(Action<Builder> define)
            => GeneratedSchema<TSource>.DefinedObject(BuildMembers(define));

        internal static GeneratedMember<TSource>[] BuildMembers(Action<Builder> define,
            GeneratedMember<TSource>[]? existing = null)
        {
            ArgumentNullException.ThrowIfNull(define);
            var fields = new Builder();
            // An inspection rule can explicitly include members ignored by default.
            if (existing is not null) fields.members.AddRange(existing);
            try { define(fields); }
            finally { fields.closed = true; }
            return [.. fields.members.OrderBy(m => m.DefinitionName, StringComparer.Ordinal)];
        }

        /// <summary>取得値を分解せず、単一の値として比較する項目を登録します。</summary>
        public void Scalar<TValue>(FieldId id, Func<TSource, TValue> getter, Func<CultureInfo, string?>? label = null)
            => Add(id, getter, GeneratedSchema<TValue>.Scalar(null, null, null), label);

        /// <summary>取得した値を子項目の入力として共有します。</summary>
        public void Group<TGroup>(FieldId id, Func<TSource, TGroup> getter,
            Action<FieldCatalog<TGroup>.Builder> define, Func<CultureInfo, string?>? label = null)
            => Add(id, getter, FieldCatalog<TGroup>.Builder.Bind(define), label);

        /// <summary>元の位置で照合する列と、その要素の構造を定義します。</summary>
        public void Repeat<TElement>(FieldId id, Func<TSource, IReadOnlyList<TElement>?> getter,
            Action<FieldCatalog<TElement>.Builder> define, Func<CultureInfo, string?>? label = null)
        {
            var element = FieldCatalog<TElement>.Builder.Bind(define);
            Add(id, getter, GeneratedSchemaFactory.Sequence<IReadOnlyList<TElement>?, TElement>(x => x!, () => element), label);
        }

        /// <summary>一意のキーで照合する列と、その要素の構造を定義します。</summary>
        /// <remarks>キーと値で同じ取得処理を使う場合は同じ関数を渡してください。キー照合は項目の値比較と独立です。</remarks>
        public void Repeat<TElement, TKey>(FieldId id, Func<TSource, IReadOnlyList<TElement>?> getter,
            Func<TElement, TKey> key, Action<FieldCatalog<TElement>.Builder> define,
            IEqualityComparer<TKey>? comparer = null, string? policyId = null, Func<CultureInfo, string?>? label = null)
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(key);
            _ = InspectionIdentity.CreateTyped(comparer, policyId);
            var element = FieldCatalog<TElement>.Builder.Bind(define);
            Add(id, getter, GeneratedSchemaFactory.KeyedCore<IReadOnlyList<TElement>?, TElement, TKey>(
                x => x!, () => element, key, comparer ?? EqualityComparer<TKey>.Default, policyId), label);
        }

        /// <summary>子の入力に共通の定義を使います。配下の自動 ID は親からの経路で決まります。明示 ID は維持します。</summary>
        public void Group<TGroup>(FieldId id, Func<TSource, TGroup> getter, FieldSchema<TGroup> schema,
            Func<CultureInfo, string?>? label = null)
        {
            ArgumentNullException.ThrowIfNull(schema);
            Add(id, getter, schema.Definition, label);
        }

        /// <summary>位置で照合する列の各要素に、同じ定義を使います。</summary>
        public void Repeat<TElement>(FieldId id, Func<TSource, IReadOnlyList<TElement>?> getter,
            FieldSchema<TElement> schema, Func<CultureInfo, string?>? label = null)
        {
            ArgumentNullException.ThrowIfNull(schema);
            Add(id, getter, schema.AsSequence(), label);
        }

        /// <summary>キーで照合する列の各要素に、同じ定義を使います。</summary>
        public void Repeat<TElement, TKey>(FieldId id, Func<TSource, IReadOnlyList<TElement>?> getter,
            Func<TElement, TKey> key, FieldSchema<TElement> schema, IEqualityComparer<TKey>? comparer = null,
            string? policyId = null, Func<CultureInfo, string?>? label = null) where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(schema);
            Add(id, getter, schema.AsKeyedSequence(key, comparer, policyId), label);
        }

        private void Add<TValue>(FieldId id, Func<TSource, TValue> getter, GeneratedSchema<TValue> schema,
            Func<CultureInfo, string?>? label)
        {
            ArgumentNullException.ThrowIfNull(id);
            Register(id.Value, getter, schema, label, id.Value);
        }

        internal void RequireOpen()
        {
            if (closed) throw new InvalidOperationException("Field definition has already completed.");
        }

        internal void Register(GeneratedMember<TSource> calculated)
        {
            RequireOpen();
            members.Add(calculated);
        }

        internal void Register<TValue>(string name, Func<TSource, TValue> getter, GeneratedSchema<TValue> schema,
            Func<CultureInfo, string?>? label, string? fixedId = null, ProjectionOverride? projectionDefaults = null)
        {
            RequireOpen();
            ArgumentNullException.ThrowIfNull(getter);
            members.Add(GeneratedMember<TSource>.Create(new(name, label: label, projectionDefaults: projectionDefaults,
                presentationOwner: typeof(TSource)), getter, () => schema, keyFormatter: schema.ValueLabel, fieldId: fixedId));
        }
    }
}
