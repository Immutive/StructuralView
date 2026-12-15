# 配列の 2 番目の金額だけを比較する

買い物かごには割引額の配列と、商品ごとの明細があります。明細は並び替わるので ID で追い、割引額と手数料は位置ごとに意味が決まっているので添字で選びます。

```csharp
[GenerateStructureSchema("cart")]
internal sealed record Cart(int[] Discounts, CartLine[] Lines);
internal sealed record CartLine([property: StructureSchemaKey] int Id, int[] Fees);
```

値のツリーで `Discounts` の直下にあるのは一つずつの金額です。`Lines` の下には明細があり、それぞれの `Fees` の下に手数料があります。`ByIndex(1)` は元の配列の 2 番目を指します。

```csharp
var before = new Cart([10, 20], [new(7, [2, 3]), new(8, [5, 6])]);
var after = new Cart([11, 15, 5], [new(8, [9, 7]), new(7, [1, 4])]);
var fields = Cart.StructureFields;
var selected = Cart.StructureSchema.Select(
    fields.Discounts.ByIndex(1),
    fields.Lines.ByKey(7).Fees.ByIndex(1));
var comparison = selected.Compare(before, after);
```

| 選んだ値 | 変更前 | 変更後 |
|---|---:|---:|
| 2 番目の割引額 | 20 | 15 |
| 明細 7 の 2 番目の手数料 | 3 | 4 |

変更は 2 件です。割引額の末尾に追加された 5 も含めて比較したい場合は、`fields.Discounts.All()` を指定します。[実行例と期待値](../tests/StructuralView.AotSmoke/SequenceExample.cs)

## 条件や欠損を扱う

- `fields.Discounts.Where(amount => amount > 17)` は、変更前後のどちらかで条件を満たす位置を選びます。この例では 20 と 15 を比較します。[翻訳や書式を反映した検索](display.md#表示文字列で明細を探す)には `WhereDisplayValue(style, test)` を使います。
- `Read` で指定した位置に要素がなければ `Missing`、途中の配列自体が null なら `NullAncestor` です。`int?[]` で要素の値が null の場合は `Present` です。
- `All()` と `ByIndex` の選択は保存・復元できます。条件関数を含む選択は実行時に作ります。

## 実行時に割引額だけを定義する

`RepeatValues` にはコレクションと要素の宣言型を順に指定します。1 次元配列と `IReadOnlyList<T>` を実装する型に使えます。

```csharp
var discounts = StructureSchema.Define<Cart>("discounts",
    b => b.RepeatValues<int[], int>("Discounts", cart => cart.Discounts));
```

### 配列と読み取り専用リストを同じ設定で読む

[割引額と手数料の例](../examples/OrderReview/Adjustments.cs) では、割引額を `decimal[]`、手数料を `IReadOnlyList<decimal?>` に格納します。2 番目の割引額と先頭の手数料だけを選び、生成した定義で保存した選択を同じ ID の手書き定義と Reflection でも復元します。

| 先頭の手数料 | 取得状態 | 値 |
|---|---|---|
| 金額は未確定 | `Present` | `null` |
| 金額が確定 | `Present` | `7` |
| 手数料の一覧が空 | `Missing` | なし |

[生成・Reflection・手書きの使い分け](views.md)　｜　[選択と取得](selection.md)
