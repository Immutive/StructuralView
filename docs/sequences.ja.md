# 配列の位置を指定して値を比較する

[English](sequences.md) ・ [ガイド一覧](README.ja.md)

買い物かごには割引額の配列と、商品ごとの明細があります。明細は並び替わるので ID で追い、割引額と手数料は位置ごとに意味が決まっているので添字で選びます。

値のツリーで `Discounts` の直下にあるのは一つずつの金額です。`Lines` の下には明細があり、それぞれの `Fees` の下に手数料があります。`ByIndex(1)` は元の配列の 2 番目を指します。

[パッケージを参照するコンソールアプリ](package-usage.ja.md)の `Program.cs` 全体です。配列は結果を使い終わるまで変更しません。

```csharp
using System;
using System.Linq;
using Immutive.StructuralView;

var before = new Cart([10, 20], [new(7, [2, 3]), new(8, [5, 6])]);
var after = new Cart([11, 15, 5], [new(8, [9, 7]), new(7, [1, 4])]);
var fields = Cart.StructureFields;
// Follow the line by ID across reordering, then select its fee by position.
// 明細は移動しても ID で追い、その明細内の手数料は位置で選びます。
var selected = Cart.StructureSchema.Select(
    fields.Discounts.ByIndex(1),
    fields.Lines.ByKey(7).Fees.ByIndex(1));
var comparison = selected.Compare(before, after);
Console.WriteLine(string.Join(", ", comparison.Before.Values.Select(v => v.Value)));
Console.WriteLine(string.Join(", ", comparison.After.Values.Select(v => v.Value)));
Console.WriteLine(comparison.Changes.Count());

// Read all discounts with a separate, handwritten schema.
// 手書きの定義では、割引額だけをすべて読みます。
var discounts = StructureSchema.Define<Cart>("discounts",
    b => b.RepeatValues<int[], int>("Discounts", cart => cart.Discounts));
Console.WriteLine(discounts.Read(after).Values.Count());

[GenerateStructureSchema("cart")]
internal sealed record Cart(int[] Discounts, CartLine[] Lines);
internal sealed record CartLine([property: StructureSchemaKey] int Id, int[] Fees);
```

最初の 2 行は選んだ金額、続く 2 行は変更件数と改訂後の割引額の総件数です。

```text
20, 3
15, 4
2
3
```

| 選んだ値 | 変更前 | 変更後 |
|---|---:|---:|
| 2 番目の割引額 | 20 | 15 |
| 明細 7 の 2 番目の手数料 | 3 | 4 |

変更は 2 件です。割引額の末尾に追加された 5 も含めて比較したい場合は、`fields.Discounts.All()` を指定します。[実行例と期待値](../tests/StructuralView.AotSmoke/SequenceExample.cs)

## 条件や欠損を扱う

- `fields.Discounts.Where(amount => amount > 17)` は、変更前後のどちらかで条件を満たす位置を選びます。この例では 20 と 15 を比較します。[翻訳や書式を反映した検索](display.ja.md#表示文字列で明細を探す)には `WhereDisplayValue(style, test)` を使います。
- `Read` で指定した位置に要素がなければ `Missing`、途中の配列自体が null なら `NullAncestor` です。`int?[]` で要素の値が null の場合は `Present` です。
- `All()` と `ByIndex` の選択は保存・復元できます。条件関数を含む選択は[実行時に作ります](filters.ja.md)。

<a id="実行時に割引額だけを定義する"></a>

## 実行時に配列の項目を定義する

`RepeatValues` にはコレクションと要素の宣言型を順に指定します。1 次元配列や、`IReadOnlyCollection<T>` を実装する一覧に使えます。

上の `discounts` は `cart` とは別のスキーマ ID を持つため、`cart` で保存した選択をそのまま復元できません。選択を引き継ぐ場合は、次の例のようにスキーマ ID、項目 ID、照合規則をそろえます。

### 配列と読み取り専用リストを同じ設定で読む

[割引額と手数料の例](../examples/OrderReview/Adjustments.cs) では、割引額を `decimal[]`、手数料を `IReadOnlyList<decimal?>` に格納します。2 番目の割引額と先頭の手数料だけを選び、生成した定義で保存した選択を同じ ID の手書き定義と Reflection でも復元します。

次の例は独立した `Program.cs` です。両方の定義で `rates`、`discount`、`Fees` を共通にしています。保存した一つの選択から、2 番目の割引額と先頭の手数料を順に読みます。

```csharp
using Immutive.StructuralView;

var generated = Rates.StructureSchema;
var settings = generated.Select(Rates.StructureFields.Discounts.ByIndex(1),
    Rates.StructureFields.Fees.ByIndex(0)).SaveSelection();
var manual = StructureSchema.Define<Rates>("rates", b =>
{
    b.RepeatValues<int[], int>("discount", x => x.Discounts);
    b.RepeatValues<IReadOnlyList<decimal?>, decimal?>("Fees", x => x.Fees);
});
var restored = manual.RestoreSelection(settings);
foreach (var value in restored.Read(new Rates([10, 20], [7m])).Values)
    Console.WriteLine(value.Value);

[GenerateStructureSchema("rates")]
public record Rates(
    [property: StructureSchemaMemberId("discount")] int[] Discounts,
    IReadOnlyList<decimal?> Fees);
```

```text
20
7
```

割引額を `[20, 10]` に並べ替えると、同じ位置で返る値は 10 に変わります。移動後も同じ要素を追うには[固定のキーで照合](keys.ja.md)します。

| 先頭の手数料 | 取得状態 | 値 |
|---|---|---|
| 金額は未確定 | `Present` | `null` |
| 金額が確定 | `Present` | `7` |
| 手数料の一覧が空 | `Missing` | なし |

### 添字を持たない一覧で位置を選ぶ

`IReadOnlyCollection<int> Costs` に、金額を 2、3 の順で入れた `Queue<int>` を渡すと、`Costs.ByIndex(1)` は 3 を選びます。添字のない一覧は列挙した順に 0 から位置が決まります。位置で比べる場合は、同じ順で列挙できるデータを使ってください。列挙時にほかの要素も取り出すことがあります。

| 一覧の内容 | 生成した項目からの指定 | 手書きの定義 |
|---|---|---|
| 金額のような単一値 | `fields.Costs.ByIndex(1)` | `RepeatValues` |
| ID で追う商品 | `fields.Products.ByKey(7).Price` | `Repeat` にキーの取得方法を指定 |
| 同じ型の子部品 | `fields.Children.ByIndex(0).Id` | `RepeatSelf` で子にも同じ定義を適用 |

自己参照する一覧も、要素に `[StructureSchemaKey]` があれば、親ごとにそのキーで照合します。辞書や集合を使うときは `IReadOnlyDictionary<TKey, TValue>` や `IReadOnlySet<T>` など、[照合方法が分かる型](keys.ja.md)で宣言してください。集合を `IReadOnlyCollection<T>` として渡すと、位置による照合は拒否されます。

[読み取り専用コレクションと子部品の生成テスト](../tests/StructuralView.GeneratorTests/Program.cs)では、保存した選択を Reflection の定義でも復元し、同じ値が得られることを確認します。

[生成・Reflection・手書きの使い分け](views.ja.md)　｜　[選択と取得](selection.ja.md)
