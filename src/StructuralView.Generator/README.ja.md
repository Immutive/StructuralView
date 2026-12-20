# Immutive.StructuralView.Generator

[English](README.md) · [ガイド一覧](../../docs/README.ja.md)

`Immutive.StructuralView` パッケージに同梱するソース生成器です。[注文の実行例](../../docs/package-usage.ja.md)では、モデルの宣言から、並べ替え後の明細を比較するところまで試せます。

| 症状 | 調べる順序 |
|---|---|
| `StructureFields` が見つからない | モデルのディレクトリで `dotnet --version` を実行します。SDK 10 または 11、C# 14 以降、モデル側のパッケージ参照と `[GenerateStructureSchema("orders")]` を確認し、ビルド時の最初の `SVGEN` 診断を読みます。 |
| モデル側でしか使えない | [プロジェクトを分ける例](../../skills/structuralview/SKILL.ja.md)で型の公開範囲、プロジェクト参照、二つの名前空間を確認します。 |
| 特定の項目がない | 公開 getter、除外設定、名前の衝突を確認します。位置パラメーターなら `[property: StructureSchemaKey]` でプロパティに属性を付けます。 |

<a id="注文から単価を選ぶ"></a>

## 入れ子の項目を型付きで選ぶ

1. .NET 10 以降で C# 14 を使い、モデルを宣言するプロジェクトにパッケージを追加します。モデルと利用側が別のプロジェクトなら、[両方に同じ版を追加](../../skills/structuralview/SKILL.ja.md)します。
2. `using Immutive.StructuralView;` を指定し、[注文モデル](../../tests/OrderExample/Order.cs)のように `Order` に `[GenerateStructureSchema("orders")]` を付けます。保存した選択の復元に使うため、スキーマ ID は安定した名前にします。レコードの明細 ID には `[property: StructureSchemaKey]` を付けます。
3. ビルドすると C# 14 の静的拡張プロパティが生成されます。利用側ではモデルの名前空間を `using` で読み込みます。モデルに `partial` は不要です。

[注文を比較するコード](../../examples/OrderReview/Program.cs)で次の指定を確認できます。

- `Order.StructureSchema` は、注文を読み、比較するための `StructureSchema<Order>` です。`Order.StructureSchema.Read(order)` で一つの注文を `StructureTree` として読み取れます。
- `Order.StructureFields.Lines.ByKey(7).UnitPrice` で明細 7 の単価を指定します。明細が移動しても同じ ID を追跡します。条件で選ぶ場合は[同じ一覧の項目で絞り込みます](../../docs/filters.ja.md)。

## 一覧、辞書、集合

[在庫の実行例](../../examples/OrderReview/Stock.cs)は価格表、商品、出荷対象を一緒に比較します。

- `Dictionary<string, decimal>` の価格表では `Stock.StructureFields.Prices.ByKey("A")` で商品 A の価格を選べます。`HashSet<string>` の出荷対象には `Stock.StructureFields.Codes.All()` を使えます。
- `Dictionary<string, Product>` なら `var products = Stock.StructureFields.Products;` として、`products.ByKey("A").Price` と `products.ByKey("A").Get(products.Price)` は同じ選択です。照合には辞書のキーを使います。`Product` に一覧用の `[StructureSchemaKey]` があっても変わりません。

一覧は `IReadOnlyCollection<T>`、辞書は `IReadOnlyDictionary<TKey, TValue>`、集合は `IReadOnlySet<T>` でも宣言できます。辞書のキーには null 非許容の単一値、値には単一値または null 非許容のオブジェクト、集合の要素には単一値を指定します。辞書や集合を位置で選ぶ `ByIndex` は生成しません。[キーの照合規則を取得できる実装](../../docs/keys.ja.md#キーの有無と照合規則)を使ってください。

## 目的の項目が見つからないとき

公開インスタンスフィールドと、公開の getter があるインスタンスプロパティを確認してください。インデクサー、静的メンバー、`[StructureSchemaIgnore]` を付けた項目は展開しません。照合キーを兼ねる項目を除いても、キーは照合に使われます。

- `Order` や基底型に `StructureFields` または `StructureSchema` というメンバーがある場合、生成クラスの `OrderStructure.Schema` と `OrderStructure.StructureFields` を使います。型名自体が `StructureFields` なら `StructureFieldsStructure.Schema` と `StructureFieldsStructure.StructureFields` です。
- `Sales` 型の中の `Order` 型でも `Sales.Order.StructureSchema` が使えます。上の名前の衝突があれば `Sales_OrderStructure.Schema` を使います。
- 同じ型が `Count` と `get_Count` という二つの公開フィールドを持つ場合、生成するプロパティのアクセサー名と重なるため、後者を `_get_Count` として公開します。項目 ID は元のままです。

## 診断への対処

| ID | 既定の重大度 | 確認すること |
|---|---|---|
| `SVGEN001` | エラー | 空白だけでないスキーマ ID と、インスタンスを持てるルートを指定します。宣言は外側の型も含めて `public` または `internal` の非ジェネリック型にし、生成クラスと同名の型がないか確認します。 |
| `SVGEN002` | エラー | [生成可能な構造](../../docs/generated-shapes.ja.md)を確認します。一覧をルートにしたいならレコードのメンバーにします。`object` は具体的な宣言型にするか、値全体を比較するメンバーに `[StructureSchemaScalar]` を付けます。 |
| `SVGEN003` | エラー | 同じ親の中の項目 ID を一意にします。照合キーの重複指定や null 許容型、矛盾する属性、[書式やリソースの設定](../../docs/display-defaults.ja.md)を点検します。 |
| `SVGEN004` | 情報 | レコードで `[field: StructureSchemaKey]` と書くと、属性が非公開の格納先に付きます。公開プロパティに適用する場合は `[property: StructureSchemaKey]` に直します。 |
| `SVGEN005` | エラー | 検証規則のシグネチャと、依存する項目の名前と型を確認します。 |
| `SVGEN006` | 警告 | `Select`、`RestoreSelection`、`RestoreSelectionParts` の直後に完全なスキーマが必要な操作を呼んでいます。[選択前のスキーマを使います](../../docs/selection.ja.md#項目を画面で選ぶ)。 |

生成に失敗しても Reflection には自動で切り替わりません。[外部モデルに規則を指定する方法](../../docs/type-rules.ja.md)や[手書き定義](../../docs/views.ja.md)も選べます。対応する正常例と誤用例は[生成器のテスト](../../tests/StructuralView.GeneratorTests/Program.cs)で確認できます。
