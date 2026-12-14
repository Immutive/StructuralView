# 明細 7 を選んだ後で小計を追加する

注文で明細 7 の単価 100 を選んだ。次に小計も見たい。数量が 2 から 4 に変わったので、小計の差分は **200 → 400 の 1 件**になる。明細 8 の小計 900 は計算しない。

[実行例](Program.cs) は製品の公開 API だけを使う。以下の `Selected<T>` と `LineSelection` はこの例の試作。

## 今の Select が返すもの

```csharp
var seven = lines.ByKey(7);
var current = orders.Select(seven.Get(price));
var tree = current.Read(before); // 100
```

`current` も `StructureSchema<Order>`。読み取りと比較の対象は明細 7 の単価に絞られる。`GetFields()` には未選択の備考も残り、`ExportStructure` で元の注文定義と比べても差はない。`current` での `Extend`、再度の `Select`、`RestoreSelection` はコンパイルできるが実行時に失敗する。明細 8 に選び直すときは `orders.Select(lines.ByKey(8).Get(price))` と書く。

## A　定義を拡張してから実行対象を選ぶ

```csharp
StructureField<Line, int> subtotal = null!;
var priced = orders.Extend(lines, "pricing", b => subtotal = b.Scalar("Subtotal", Subtotal));
var quote = Selected<Order>.Create(priced, seven.Get(price), seven.Get(subtotal));
var result = quote.Compare(before, after);
```

`quote` は取得・比較・選択の保存だけを提供する。定義の参照と変更は `priced` に集まり、`quote.Extend(...)` はコンパイルできない。製品で `Select` と `RestoreSelection` の戻り値を分けるなら、結果を `StructureSchema<T>` で受け取るコードの変更が必要になる。

## B　選んだ明細に小計を追加する

```csharp
var pick = LineSelection.Create(orders, lines, seven, price);
var expanded = pick.Extend("pricing", "Subtotal", Subtotal);
var result = expanded.Selected.Compare(before, after);
```

追加時に元の定義を拡張し、保持していた `seven` を新しい項目にも適用して選び直す。`pick` は単価のみ、`expanded.Selected` は単価と小計を読む。`expanded.Definition` は A と同じ全体の定義になる。

| 検証 | 結果 |
|---|---|
| A と B の明細 7 | 並べ替え後も小計だけが変化。計算は左右で各 1 回。原価・備考の取得は 0 回 |
| A の入れ子 | 全注文に小計を定義。2 番目の注文の明細 7 を指定して復元すると、別の注文に同じキーがあっても計算は対象の左右で各 1 回 |
| B の条件を `lines.Where(name, value => value == "Pen")` に変更 | 7 の品名が Ink になると変更後の単独取得は 0 件。比較では片側が一致するため 200 → 400 を検出 |
| 追加項目だけに誤って `All()` を適用 | キー指定でも品名条件でも、明細 8 の小計 900 まで取得 |
| 選択を保存して復元 | 追加前の選択は追加後も単価だけ。追加後の選択は小計の定義がないと拒否。関数による条件の保存も拒否 |

**提案**　基本は A。B は同一条件で選んだ明細へ繰り返し項目を足す用途で便利だが、同じ注文で「7 の単価と 8 の小計」も選べる。そこに税額を足す場合、対象が 7 か 8 か両方かを自動で決められない。B を採るなら条件を一つ指定した範囲に限定する。B の試作は注文の明細 1 箇所と単一値の追加だけを扱う。B の入れ子、復元結果への再追加、生成コードとの統合、性能は未検証。

## 再現

.NET 10・11 の Release で上記の結果を検査した。

```sh
dotnet run --project eng/spikes/SelectedSchema -c Release -f net10.0
dotnet run --project eng/spikes/SelectedSchema -c Release -f net11.0
```
