# 単価だけの価格表と、注文から単価だけを読む指定

「単価だけに絞る」には二つの使い方がある。**価格表を別の画面でも使い、後で税額を追加したい**なら、項目を減らした新しいスキーマが便利だ。**今回の比較で単価だけを見たい**なら、注文の定義を保ったまま読む範囲を指定できる。

明細 7 の単価は 100、明細 8 は 300 から 400 に変わる。[実行例](Program.cs) は同じ注文を次の三通りで扱う。

| 使い方 | 定義に含まれる値項目 | 変更前の取得値 | 比較結果 | 後から Extend |
|---|---|---|---|---|
| ① 単価だけの価格表を定義 | 単価 | 100、300 | 8 の単価が変更 | 可能 |
| ② 注文で全明細の単価を選ぶ | 明細 ID・単価・小計・備考 | 100、300 | 8 の単価が変更 | 元の注文定義に対して可能 |
| ③ 注文で明細 7 の単価を選ぶ | 明細 ID・単価・小計・備考 | 100 | 変更なし | 元の注文定義に対して可能 |

## ① に税額を追加してから、明細 7 を選ぶ

```csharp
var priceList = DefineOrder(priceOnly: true);
var prices = priceList.Repeat<Line>("Lines");
var unitPrice = prices.Element.Field<int>("Price");
StructureField<Line, int> tax = null!;
var taxed = priceList.Extend(prices, "tax", b => tax = b.Scalar("Tax", Tax));
var seven = prices.ByKey(7);
var quote = taxed.Select(seven.Get(unitPrice), seven.Get(tax));
```

単価 100 と単価あたりの税額 10 を取得する。明細 ID を表示・比較する項目から外しても、照合には ID を使う。この例で読んだキーは 7 と 8、税額を計算したのは 7 だけだった。

① は現行の `Define` で明示的に作った。**元の定義から指定項目だけを残す変換**を将来設けるなら、① と同じ結果を目指せる。親の繰り返しとキー規則を保ち、項目の追加や選択を続けられる。既存の `Select` でこの変換はできない。

## ② と ③ の違いは保存先にも表れる

```csharp
var allPrices = orders.Select(lines.All().Get(price));
var onePrice = orders.Select(lines.ByKey(7).Get(price));
```

現行の `Select` も新しい `StructureSchema<Order>` を返す。`GetFields()` には備考、`GetDescendants()` には小計が残る。選択後に直接 `Extend` すると例外になる。

- `ExportStructure` は定義を記録する。比較のため同じスキーマ ID を使うと、元の注文から①への変更は 3 項目の削除。②・③は変更なし。取得関数は保存されない。
- `SaveSelection` には②と③で異なる対象が記録される。元の定義に税額を追加してから選択を復元しても、税額は自動で選ばれない。

## 7 の単価と 8 の小計を選んでいた場合

税額を加える明細は 7、8、両方のどれもあり得る。小計と同じ 8 に限定するなら、税額を追加した定義に対して次のように指定できる。

```csharp
var eight = lines.ByKey(8);
var result = withTax.Select(lines.ByKey(7).Get(price), eight.Get(subtotal), eight.Get(orderTax));
```

取得値は 100、900、30。税額の計算は 8 の 1 回だけ。

```sh
dotnet run --project eng/spikes/SchemaScope -c Release -f net10.0
dotnet run --project eng/spikes/SchemaScope -c Release -f net11.0
```
