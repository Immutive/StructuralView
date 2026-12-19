# モデルを変えずに計算項目を追加する

[English](extensions.md) ・ [ガイド一覧](README.ja.md)

計算を一つ足す場合は、[`Extend` で `Scalar` を追加する例](first-schema.ja.md#生成したスキーマを拡張する)から試せます。数量 2、単価 100 の明細なら `line.Quantity * line.UnitPrice` は 200 です。同じ入力で複数の値を計算するときは、計算用の型にまとめられます。

**`Program.cs` は全体を置き換えます。** この例で使う `Order` と `Line` も新しく宣言します。項目を追加して選ぶ部分は `quote.Select(...)` までです。その後で選択の復元と変換回数を確かめます。

見積書に小計と税込額を追加します。[パッケージを追加したアプリ](package-usage.ja.md)の `Program.cs` に次の二つのコードを順に貼り付けます。[実行例](../tests/TypedPricing/Program.cs) ・ [入れ子の値を選ぶ例](../tests/TypedPricing/TypedViews.cs)

```csharp
using Immutive.StructuralView;

var lines = Order.StructureFields.Lines;
var calls = 0;
var quote = Order.StructureSchema.Extend(lines.Source, Pricing.StructureSchema,
    line => { calls++; return new Pricing(line); }, out var pricing);
var line7 = lines.ByKey(7);
var subtotal = pricing.Get(Pricing.StructureFields.Subtotal);
var total = pricing.Get(Pricing.StructureFields.Total);
var selected = quote.Select(line7.Quantity, line7.Get(subtotal), line7.Get(total));
var before = new Order([new(7, 2, 100m), new(8, 1, 20m)]);
var after = new Order([new(8, 1, 20m), new(7, 3, 100m)]);
_ = quote.Select(line7.Quantity).Read(before).Values.Single().Value;
if (calls != 0) throw new Exception("Unexpected calculation");
var changes = quote.RestoreSelection(selected.SaveSelection()).Compare(before, after).Changes.ToArray();
foreach (var change in changes) Console.WriteLine($"{change.Before!.Value} → {change.After!.Value}");
if (changes.Length != 3 || calls != 2) throw new Exception($"Count {changes.Length}, calls {calls}");
```

同じファイルの末尾にモデルを宣言します。

```csharp
[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);
public sealed record Line([property: StructureSchemaKey] int Id, int Quantity, decimal UnitPrice);
[GenerateStructureSchema("pricing")]
public sealed class Pricing(Line line)
{
    public decimal Subtotal => line.Quantity * line.UnitPrice;
    public decimal Total => Subtotal * 1.1m;
}
```

並べ替え後も ID 7 を追跡します。数量は 2 → 3、小計は 200 → 300、税込額は 220 → 330 です。

| 選択 | 変換回数 |
|---|---|
| 数量だけ | 0 回 |
| 小計と税込額 | 変更前後に 1 回ずつ。各時点で計算モデルを共有 |

`calls` は変換回数です。`Total` の中で `Subtotal` を読むと再び掛け算をします。[高価な処理は計算モデル内で共有できます](views.ja.md#単価を一度だけ取得して金額と税額に使う)。

## 二つの Get が決めること

見積もりの例では、`pricing` は `Extend` で追加した定義を指し、`line7` は元の一覧でキー 7 を選ぶ指定です。元の数量の指定は拡張後にも使えます。追加した小計と税込額は拡張後のスキーマで選んでください。

- `pricing.Get(Pricing.StructureFields.Total)` で、今回追加した計算モデルの税込額を選びます。
- `line7.Get(total)` で、ID 7 の明細を選びます。

保存した選択に変換関数は入りません。[再起動後](restart.ja.md)は同じ計算モデルと変換を追加し、`quote.RestoreSelection` で復元します。

## 追加先と入力の選び方

[追加分の数量](https://immutive.github.io/StructuralView/ja/playground/?workflow=pricing)を 7 から 8 に変えてください。基本料金の税額は 8 ユーロのまま、追加分の税額は 7 から 8 ユーロに変わります。どちらにも[同じ関数 `QuoteFor(Service)`](../examples/Workflows/Pricing.cs) を使います。

| 追加先 | 計算への入力 | `Extend` に渡す変換 |
|---|---|---|
| 単独のサービス | ルートのサービス | `QuoteFor` |
| 基本サービスのグループ（繰り返しの外） | ルートの契約 | `plan => QuoteFor(plan.Base)`。グループが null なら呼び出さない |
| 追加分の繰り返し | 個々のサービス | `QuoteFor` |

グループに `QuoteFor` を直接渡すと CS1503 が出ます。一つの定義で両方の枝に追加するなら ID を分けます。[正しい指定と拒否される指定を比べる](../tests/StructuralView.GeneratorTests/PricingContracts.cs)

### 単一値を一括で追加する

| 対象 | 1 項目 | [計算モデル](bulk-pricing.ja.md) |
|---|---|---|
| 元の宣言型が同じすべての配置 | `ExtendAll<Charge>("fees", b => …)` | `ExtendAll<Charge, Prices>(view, Calculate, out var fields)` |
| 同じ定義を共有する配置だけ | `ExtendShared(shared, "fees", b => …)` | `ExtendShared(shared, view, Calculate, out var fields)` |

`ExtendAll(view, Calculate, out var fields)` は入力型を推論できません（CS0411）。[利用例 14](https://immutive.github.io/StructuralView/ja/playground/?case=14) のように型引数を二つ指定するか、`(Charge c) => Calculate(c)` と書きます。

- 共有指定では、ID と内容が同じでも別々に作った定義を区別します。両操作とも自己参照を含み、別の ID で合成した定義には広げません。単位と比較規則は全配置で共有します。
- 親だけに追加する場合は `ExtendRoot(b => …)` を使います。[適用範囲を比べる](../tests/ExtensionScopes/Program.cs)

### 項目を選ぶ前に

- 計算モデルには選択前の再利用可能なオブジェクト定義（生成・手書き・Reflection）を使います。項目 ID と追加の ID は重複できません。[一括追加では `Without` で除いた ID も使えません](../tests/ExtensionScopes/Boundaries.cs)。
- 計算モデルが入れ子なら枝ごとに `Extend` を使います。`fields.Get` で選べるのは直下や子グループの単一値です。`All()` でも繰り返しは経由できません。別の変換で追加した項目とは混在できません。
- [孫部品に追加する例](../tests/ExtensionScopes/Program.cs)では `children.All().Repeat(nested)` を使います。外側の一覧のキーや位置は、定義を完成させてから `Select` で絞ります。

```sh
dotnet run --project tests/TypedPricing -c Release -f net10.0
dotnet run --project tests/ExtensionScopes -c Release -f net10.0
```

複数の一覧に同じ計算を追加するには、[対象の型を使う箇所にまとめて登録](bulk-pricing.ja.md)します。
