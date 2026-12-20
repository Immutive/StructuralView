# 表示を切り替え、翻訳の不足を調べる

[English](display-defaults.md) ・ [ガイド一覧](README.ja.md)

見積書の送料を購入者の画面では隠し、社内の確認画面では表示します。どちらの画面も同じ比較結果を使います。フランス語の訳が不足していれば、見積書を受け取る前に不足の一覧を作れます。

[生成・Reflection・手書きの定義を照合する実行例](../tests/DisplayContracts/DisplayDefaults.cs) では、入れ子の明細、辞書のキー、再帰する部品も検証します。リポジトリのルートから実行できます。

```sh
dotnet run --project tests/DisplayContracts -c Release -f net10.0
dotnet run --project tests/DisplayContracts -c Release -f net11.0
```

<a id="見積書を二つの画面に表示する"></a>

## 同じデータを二つの画面に表示する

[利用の準備](package-usage.ja.md) を済ませたコンソールプロジェクトで、プロジェクトファイルの `<PropertyGroup>` に `<RootNamespace>OrderExample</RootNamespace>` を追加します。プロジェクト直下に [既定の英語](../tests/DisplayContracts/EstimateLabels.resx)、[日本語](../tests/DisplayContracts/EstimateLabels.ja.resx)、[フランス語](../tests/DisplayContracts/EstimateLabels.fr.resx) の 3 ファイルを置きます。次が `Program.cs` 全体です。

```csharp
using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using Immutive.StructuralView;

namespace OrderExample;

[GenerateStructureSchema("estimate")]
[StructureDisplayResource(typeof(EstimateLabels), KeyPattern = "{Type}_{Id}")]
internal sealed record Estimate(
    [property: StructureSchemaMemberId("Net"), DisplayFormat(DataFormatString = "{0:N2}")]
    decimal Amount,
    [property: StructureDisplayResourceKey(nameof(EstimateLabels.Freight)), StructureDisplay(Hidden = true)]
    decimal Shipping,
    [property: StructureDisplayOrder(-1), DisplayFormat(DataFormatString = "{0:N2}")]
    decimal Tax);

internal static class EstimateLabels
{
    public const string Freight = nameof(Freight);
}

internal static class Program
{
    public static void Main()
    {
        var schema = Estimate.StructureSchema;
        var fr = CultureInfo.GetCultureInfo("fr");
        // Check the exact language file before any estimates arrive.
        // 入力がなくても、言語別ファイルにない翻訳を調べられる。
        var missing = schema.GetMissingTranslations(fr);
        Console.WriteLine("フランス語の不足　" + string.Join("、", missing.Select(x => x.Key)));

        var before = new Estimate(1000m, 100m, 110m);
        var after = new Estimate(1200m, 200m, 140m);
        var comparison = schema.Compare(before, after);

        var customer = new StructureStyle
        {
            UICulture = CultureInfo.GetCultureInfo("ja-JP"),
            Culture = CultureInfo.InvariantCulture
        };
        // Keep the customer style and show shipping only in the staff view.
        // 購入者用の設定はそのまま使い、社内画面でだけ送料を表示する。
        var staff = customer.WithMember(Estimate.StructureFields.Shipping, new() { Hidden = false });
        var originalOrder = customer with { UseDefaultPlacement = false };
        var raw = customer with { UseDefaults = false };
        foreach (var style in new[] { customer, staff, originalOrder, raw })
        {
            var view = comparison.ForDisplay(style);
            Console.WriteLine(string.Join("、", view.After.Values.Select(n => n.Name + " " + n.Text)));
        }
        Console.WriteLine("変更は " + comparison.Changes.Count() + " 件");
    }
}
```

```text
フランス語の不足　Freight、Estimate_Tax
税額 140.00、商品代 1,200.00
税額 140.00、商品代 1,200.00、送料 200
商品代 1,200.00、送料 200、税額 140.00
Net 1200、Shipping 200、Tax 140
変更は 3 件
```

最初の行はフランス語の訳がないキーです。続く 4 行を順に見比べてください。

1. `customer` はモデルの既定値を使い、税額を先頭に置いて送料を隠します。
2. `staff` は送料だけを表示に変えます。
3. `originalOrder` は宣言順に送料も表示し、翻訳と数値書式を残します。
4. `raw` は表示名と書式の既定値も外します。最初の表示に戻すには `customer` を再利用します。

いずれも変更は `$.Shipping` を含めて 3 件です。論理ツリーの形と保存済みの選択は変わりません。結果を使い終わるまで入力は不変に保ちます。非表示の値も元の結果から読めるため、アクセス制御はアプリが行います。

## 名前と翻訳キーを宣言する

`StructureDisplayResource` を宣言型に付けると、その型の項目や列挙値の表示名を翻訳します。アセンブリ全体の既定値は `[assembly: StructureDisplayResource(typeof(EstimateLabels))]` で指定できます。宣言型の指定を優先します。リソース型の完全名と埋め込みリソースの基底名を合わせます。

| キー規則 | 商品代に使うキー |
|---|---|
| `{Type}_{Member}`（既定） | `Estimate_Amount`。C# のメンバー名を使用 |
| `{Type}_{Id}` | `Estimate_Net`。保存にも使うメンバー ID を使用 |
| `{Namespace}_{Type}_{Member}` | `OrderExample_Estimate_Amount`。名前空間のピリオドは下線に変換 |

送料は `StructureDisplayResourceKey` で共通キー `Freight` を指定します。別のリソースを使う場合はこの属性の `ResourceType` に型を指定します。同じリソースの自動生成キーが重複したときは、規則を変えるか、共用する項目に個別キーを指定します。

`StructureDisplayName` や .NET 標準の `Display(Name = ...)` は自動生成する名前より優先されます。個別キーと同時には指定できません。`Display` の `Order` だけを指定した場合、翻訳は通常どおり適用されます。

## 不足の検査と表示時の補完

[入門の例](quick-start.ja.md#リソースで項目名を翻訳する)では、既定の `Labels.resx` に英語を入れています。このファイルの検査には `CultureInfo.InvariantCulture` を、日本語の `Labels.ja.resx` には `CultureInfo.GetCultureInfo("ja")` を渡します。`"en"` を指定すると英語専用のファイルを探すため、既定の英語で表示できても不足と判定します。

`GetMissingTranslations(language)` は選択前の定義全体を調べ、足りない文言を `ResourceType` と `Key` の組ごとに 1 件返します。入れ子のグループ、繰り返し、非表示の項目、列挙値、辞書の列挙キー、名前の区切りも含みます。再帰する宣言は深さを指定せずに検査できます。入力や表示関数を実行しないため、明細がまだ届いていない時点でも検査できます。

**開発版で検証メッセージも調べる場合** は、`Immutive.StructuralView.Validation` を参照して `schema.GetMissingTranslations(ja, includeValidation: true)` を呼びます。[例 33](../site/Scenarios/Case33.cs) では送料の項目名に加え、`[Range]` のメッセージ `Delivery_Cost_Range` も不足しています。入力の取得や検証規則の実行は不要です。

DataAnnotations と `StructureRule` のエラー・警告は、検証時と同じく型またはアセンブリの `StructureDisplayResource` を参照します。検証属性に `ErrorMessageResourceType` と `ErrorMessageResourceName` があれば、その指定を優先します。実行時に選ぶ文言のキーは第 3 引数以降に渡してください。トリミング時にはモデルのメンバー、検証属性、規則のメソッドを保持します。[検証メッセージの検査例](../tests/ValidationContracts/TranslationAudit.cs)

項目の一覧で出力と同じ見出しを使うには、開発版の `field.GetDisplayName(ja, labels)` に `StructureLabels` を渡します。モデルのメンバーに対応しないルート、辞書キー、要素に対して、`Root`、`Key`、`Item` の個別指定、`ResourceResolver` の `RenderLabels.*`、既定値の順に参照します。[例 41](../site/Scenarios/Case41.cs) は要素を `[]` と表示します。

一覧で照合に使う列挙値を `[StructureSchemaKey, StructureSchemaIgnore]` と宣言すると、
項目から除いたキーも見出しに使うため、翻訳の検査対象になります。
[料金表の例](../tests/DisplayContracts/DisplayDefaults.cs) の `VerifyEnumLabels` では、
日本語で「特別」と表示されるキーと `ChargeKind[][]` 内の値を検査します。
手書きの定義では、`Repeat` などの `keyLabel` に見出しを取得する関数を渡し、
`WithDisplayDefaults` に検査対象のリソースを指定します。

| 見積書の検査対象 | 不足するキー | 表示時の商品代・送料・税額 |
|---|---|---|
| `CultureInfo.InvariantCulture` | なし | Amount、Shipping、Tax |
| `ja` | なし | 商品代、送料、税額 |
| `fr` | `Freight`、`Estimate_Tax` | Montant、Shipping、Tax |
| `ja-JP` | `Estimate_Net`、`Freight`、`Estimate_Tax` | 商品代、送料、税額 |

検査では指定した言語のファイルだけを調べ、空白だけの項目名も不足として扱います。表示するときは .NET のリソース検索で親言語、次に既定言語を使います。見つからなければ元のメンバー名を表示します。日本語を `ja` で共用する場合、検査対象は `ja` にします。

標準の `Display(ResourceType = ...)` は `Name` をキーとして検査します。プロパティ内で別のキーを使う場合やアプリ独自の見出しには、追加の `StructureResourceKey` を `GetMissingTranslations` の第 2 引数以降に渡せます。任意の関数の中でどのキーを参照するかは推測しません。手書きの定義では `builder.WithDisplayDefaults` に検査するキーを渡し、項目の `label` には表示用の関数を指定します。[手書きの登録例](../tests/DisplayContracts/DisplayDefaults.cs)

生成時にも中立言語のファイルを検査したい場合は、プロジェクトに `<ItemGroup><AdditionalFiles Include="EstimateLabels.resx" /></ItemGroup>` を加えます。ファイル名をリソース型名と合わせます。生成器は不足したキー、重複したキー、同じ名前の複数のファイル、不正な XML を `SVGEN003` で通知します。[生成診断のテスト](../tests/StructuralView.GeneratorTests/DisplayResourceContracts.cs)

翻訳を別プロジェクトに置いて Native AOT で発行する場合は、[言語別リソースの組み込みと検査](verification.ja.md#別のプロジェクトが持つ翻訳を組み込む)も確認してください。

## 表示上の階層と順序を変える

[明細付きの見積書](../tests/DisplayContracts/DisplayDefaults.cs) では、`Offer.Total` が見積書、`Offer.Lines` が明細、`Offer.Rates` が料率の辞書です。

| モデルでの指定 | 表示結果 | 画面ごとに元に戻す指定 |
|---|---|---|
| `StructureDisplay(Hidden = true)` | 送料を隠す | `Hidden = false` |
| `StructureDisplayOrder(-1)` | 税額を先に出す | `ClearOrder = true` |
| `StructureDisplay(Flatten = true)` | 合計グループを省き、子だけを表示する | `Flatten = false` |
| `StructureDisplay(CollectionDisplay = StructureCollectionDisplay.List)` | 明細 7 の表示名は先頭なら 0 | `CollectionDisplay = StructureCollectionDisplay.Original` |
| `StructureDisplay(CollectionDisplay = StructureCollectionDisplay.Entries)` | 料率の辞書のキーと値を別々に表示する | `CollectionDisplay = StructureCollectionDisplay.Original` |

`Flatten` に `FlattenSeparator = "/"` と `FlattenSeparatorKey = nameof(EstimateLabels.Join)` を指定すると、合計の名前を子に付けます。日本語では区切りの訳が空文字のため「合計商品代」、フランス語では区切りの訳がなく、指定した `/` を使って「Total/Montant」になります。元の位置はどちらも `$.Total.Net` です。区切りのリソース型は `FlattenSeparatorResourceType` で変更できます。画面側の `FlattenSeparatorProvider` は表示言語を受け取り、null を返すと固定の区切り、未指定ならピリオドを使います。

画面の指定は、属性の既定値、`WithType`、`WithMember`、`WithPath` の順に各設定を上書きします。グループの指定には `Offer.StructureFields.Total.Source`、明細には `Offer.StructureFields.Lines.Source` を使えます。表示名や書式は残し、配置の既定値だけを無効にするには `UseDefaultPlacement = false` を指定します。`UseDefaults = false` は既定の項目名や書式も無効にします。

一覧内の名前と金額を変える場合は[要素の表示方法](collection-display.ja.md)を選びます。
