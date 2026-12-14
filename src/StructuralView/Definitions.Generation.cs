using System.Globalization;

namespace Immutive.StructuralView;

/// <summary>モデルから型付きのスキーマと項目を指定するプロパティを生成します。</summary>
/// <remarks>
/// 各階層で Display の名前・リソース・表示順と、単一値に指定した DisplayFormat の複合書式・null の文言を使います。
/// リソースは表示時の UI カルチャで取得し、数値・日付は書式カルチャで表示します。
/// 通常の列挙値にも表示名を指定できます。Flags 列挙型は明示的なスキーマで扱ってください。
/// </remarks>
/// <param name="id">保存する選択に使う、安定したスキーマ ID。</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface, Inherited = false)]
public sealed class GenerateStructureSchemaAttribute(string id) : Attribute
{
    /// <summary>保存と復元に使うスキーマ ID です。</summary>
    public string Id { get; } = id ?? throw new ArgumentNullException(nameof(id));
}

/// <summary>このメンバーを既定の構造から除外します。</summary>
/// <remarks>照合キーを兼ねているときは、行の見出しや保存する選択にキーが残ります。</remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class StructureSchemaIgnoreAttribute : Attribute;

/// <summary>このメンバーを、一覧の要素を照合する一意なキーにします。</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class StructureSchemaKeyAttribute : Attribute;

/// <summary>C# の名前から独立した、同じ親の中で一意の項目 ID を指定します。</summary>
/// <param name="id">正規化や翻訳を行わない項目 ID。</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class StructureSchemaMemberIdAttribute(string id) : Attribute
{
    /// <summary>項目の識別子です。</summary>
    public string Id { get; } = id ?? throw new ArgumentNullException(nameof(id));
}

/// <summary>表示上の並び順を指定します。値の比較順序や項目 ID は変えません。</summary>
/// <remarks>Display の Order より優先します。</remarks>
/// <param name="order">表示順。小さい値を先に表示します。</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class StructureDisplayOrderAttribute(int order) : Attribute
{
    /// <summary>表示順です。</summary>
    public int Order { get; } = order;
}

/// <summary>固定の表示名、または UI カルチャを受け取る表示名提供メソッドを指定します。</summary>
/// <remarks>Display の Name より優先します。表示順は独立に指定できます。</remarks>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class StructureDisplayNameAttribute : Attribute
{
    /// <summary>カルチャに依存しない表示名を指定します。</summary>
    public StructureDisplayNameAttribute(string text) => Text = text ?? throw new ArgumentNullException(nameof(text));

    /// <summary>public static string? Method(CultureInfo) のメソッドを指定します。</summary>
    public StructureDisplayNameAttribute(Type provider, string method)
        => (Provider, Method) = (provider ?? throw new ArgumentNullException(nameof(provider)),
            method ?? throw new ArgumentNullException(nameof(method)));

    /// <summary>固定の表示名です。</summary>
    public string? Text { get; }
    /// <summary>カルチャごとの表示名を提供する型です。</summary>
    public Type? Provider { get; }
    /// <summary>表示名を提供する public static メソッド名です。</summary>
    public string? Method { get; }
}
