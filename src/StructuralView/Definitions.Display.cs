using System.Collections.Immutable;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;
using E = Immutive.StructuralView.Engine;

namespace Immutive.StructuralView;

/// <summary>比較には残したまま、表示するときの項目の配置を指定します。</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class StructureDisplayAttribute : Attribute
{
    /// <summary>既定の表示から項目と子孫を隠します。</summary>
    public bool Hidden { get; init; }
    /// <summary>グループを省き、直下の項目を一段上に表示します。</summary>
    public bool Flatten { get; init; }
    /// <summary>繰り上げた子に親の名前を付ける区切りです。区切りもそのキーもなければ親の名前を省きます。</summary>
    public string? FlattenSeparator { get; init; }
    /// <summary>区切りの翻訳キーです。訳がないときは FlattenSeparator、未指定ならピリオドを使います。</summary>
    public string? FlattenSeparatorKey { get; init; }
    /// <summary>区切りのリソース型です。属性では宣言型、次にアセンブリの既定値を使えます。</summary>
    public Type? FlattenSeparatorResourceType { get; init; }
    /// <summary>キー付き一覧を連番で表示したり、辞書をキーと値に展開したりします。</summary>
    public StructureCollectionDisplay CollectionDisplay { get; init; }
}

/// <summary>この型またはアセンブリで宣言する項目と列挙値の表示名に使うリソースを指定します。</summary>
/// <param name="resourceType">名前空間と型名が埋め込みリソースの基底名に対応する型。</param>
[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Struct |
    AttributeTargets.Interface | AttributeTargets.Enum, Inherited = false)]
public class StructureDisplayResourceAttribute(Type resourceType) : Attribute
{
    /// <summary>表示名を検索するリソースの型です。</summary>
    public Type ResourceType { get; } = resourceType ?? throw new ArgumentNullException(nameof(resourceType));
    /// <summary>{Type}、{Member}、{Id}、{Namespace} を使ってキーを組み立てます。既定は {Type}_{Member} です。</summary>
    public string KeyPattern { get; init; } = E.DisplayResourcePattern.Default;
}

/// <summary>項目名と検証メッセージに共通のリソースを指定します。型の指定がアセンブリより優先されます。</summary>
[AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Struct |
    AttributeTargets.Interface | AttributeTargets.Enum, Inherited = false)]
public sealed class StructuralResourceAttribute(Type resourceType) : StructureDisplayResourceAttribute(resourceType);

/// <summary>個別の項目または列挙値の表示名に使うキーを指定します。</summary>
/// <param name="key">他の項目と共用できるリソースキー。</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = false)]
public sealed class StructureDisplayResourceKeyAttribute(string key) : Attribute
{
    /// <summary>リソースキーです。</summary>
    public string Key { get; } = key ?? throw new ArgumentNullException(nameof(key));
    /// <summary>宣言型やアセンブリに指定したリソース型を上書きします。</summary>
    public Type? ResourceType { get; init; }
}

/// <summary>表示用のリソース型と翻訳キーの組です。</summary>
public sealed record StructureResourceKey
{
    private static readonly ConditionalWeakTable<Type, ResourceManager> Managers = new();

    /// <summary>埋め込みリソースとその中の一つの文言を指定します。</summary>
    public StructureResourceKey(Type resourceType, string key)
    {
        ArgumentNullException.ThrowIfNull(resourceType);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ResourceType = resourceType;
        Key = key;
    }

    /// <summary>文言を検索するリソース型です。</summary>
    public Type ResourceType { get; }
    /// <summary>リソース内のキーです。</summary>
    public string Key { get; }

    /// <summary>親言語と既定言語も使って表示用の文言を取得します。見つからない場合は null です。</summary>
    public string? GetString(CultureInfo uiCulture) => GetString(ResourceType, Key, uiCulture);

    /// <summary>表示時の言語でリソースを検索します。空の区切りも有効な文言です。</summary>
    public static string? GetString(Type resourceType, string key, CultureInfo uiCulture)
    {
        ArgumentNullException.ThrowIfNull(resourceType);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(uiCulture);
        var manager = Managers.GetValue(resourceType, static type => new ResourceManager(type));
        try { return manager.GetString(key, uiCulture); }
        catch (MissingManifestResourceException) { return null; }
        catch (MissingSatelliteAssemblyException) { return null; }
    }
}

public sealed partial class StructureBuilder<T>
{
    /// <summary>このビルダーで追加する項目の表示設定と翻訳の検査対象を指定します。元のビルダーは変わりません。</summary>
    /// <remarks>翻訳に使う関数は各項目の label などに指定します。検査では関数を呼ばずリソースを直接調べます。</remarks>
    public StructureBuilder<T> WithDisplayDefaults(StructureDisplayAttribute display, params StructureResourceKey[] resources)
    {
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(resources);
        foreach (var key in resources) ArgumentNullException.ThrowIfNull(key);
        return new(builder.WithDisplayDefaults(E.DisplayDefaults.Create(display, [.. resources], null)), context,
            HandleContext, handlePrefix);
    }
}

public sealed partial class StructureSchema<T>
{
    /// <summary>入れ子を含む定義全体で、指定した言語のファイルにない翻訳をリソース型とキーごとに一度返します。</summary>
    /// <remarks>
    /// 入力や表示関数を呼ばず、親言語・既定言語でも補いません。項目名の空白は不足とし、空の区切りは許可します。
    /// 追加のキーにはアプリ独自の見出しなどを指定できます。
    /// </remarks>
    public IReadOnlyList<StructureResourceKey> GetMissingTranslations(CultureInfo uiCulture,
        params StructureResourceKey[] additionalResources)
    {
        ArgumentNullException.ThrowIfNull(uiCulture);
        ArgumentNullException.ThrowIfNull(additionalResources);
        var required = new Dictionary<StructureResourceKey, bool>();
        foreach (var defaults in Catalog.DisplayDefaults())
        {
            foreach (var key in defaults.Resources) required[key] = true;
            if (defaults.Separator is { } separator) required.TryAdd(separator, false);
        }
        foreach (var key in additionalResources)
        {
            ArgumentNullException.ThrowIfNull(key);
            required[key] = true;
        }
        var missing = ImmutableArray.CreateBuilder<StructureResourceKey>();
        // 表示に使った ResourceManager は親言語のファイルをキャッシュしている可能性がある。
        foreach (var group in required.GroupBy(pair => pair.Key.ResourceType))
        {
            var manager = new ResourceManager(group.Key);
            ResourceSet? translations;
            try { translations = manager.GetResourceSet(uiCulture, createIfNotExists: true, tryParents: false); }
            catch (MissingManifestResourceException) { translations = null; }
            catch (MissingSatelliteAssemblyException) { translations = null; }
            using (translations)
            {
                foreach (var (key, isLabel) in group)
                {
                    string? text;
                    try { text = translations?.GetString(key.Key); }
                    catch (InvalidOperationException) { text = null; } // 文字列以外のリソース
                    if (text is null || isLabel && string.IsNullOrWhiteSpace(text)) missing.Add(key);
                }
            }
        }
        return missing.ToImmutable();
    }
}
