# 一つの注文から、比較する項目と画面に出す項目を決める

[コードと期待値](../../../tests/StructuralView.ViewKeys/OrderDisplay.cs)　｜　[採否の検討 #16](https://github.com/Immutive/StructuralView/issues/16)

## どこで何を変えるか

注文には送料、明細の一覧、割引額の配列がある。明細の並べ替えがあっても同じ商品を追いたい。手数料と割引額は規約で順序が決まっているので、2 番目の金額を使う。

| 作業 | この例での操作 | 影響範囲 |
|---|---|---|
| 注文の読み方を定義する | 生成した `Cart.StructureView` または `StructureView.From<Cart>("cart")` を使う | 元の型を編集できる場合もできない場合も、同じ形の定義を作れる |
| 照合方法を変更する | `WithKey` で明細を ID ごとに追う | 入れ替わった明細の対応が変わる。元のビューは保たれる |
| 比較できる項目を増やす | `Extend` で明細に税額を追加する | 計算した値も単価と同じように選べる |
| 読む範囲を絞る | `Select` で送料、割引額、明細 7 の単価・税額・手数料を選ぶ | 選択していない明細の金額は比較しない |
| 同じ項目を別のデータで比較する | `SaveSelection` と `RestoreSelection` の後で `Compare` を呼ぶ | 明細が動いても同じキー、同じ配列位置を使う |
| 画面の表示を変える | `Project(style)` で送料を隠し、計算項目の親を省く | 比較結果にある 5 件の変更はそのまま残る |

## 画面で分かること

| 項目 | 変更前 | 変更後 | 元の位置 |
|---|---:|---:|---|
| 割引・1 | 20 | 15 | `$.Discounts[1]` |
| 明細・7・手数料・1 | 3 | 4 | `$.Lines[7].Fees[1]` |
| 明細・7・単価 | 100 | 50 | `$.Lines[7].UnitPrice` |
| 明細・7・税額 | 10 | 5 | `$.Lines[7].catalog:pricing.Tax` |

画面には「非表示の差分は1件です。」という注記がある。送料を含めて比較したため、配送担当者には同じ比較のまま送料を表示できる。最初から送料を読まない場合は `Select` の引数から外す。

> 元の位置の文字列表現は説明用。照合には `StructurePath`、選択の保存には `SaveSelection` を使う。

## 組み合わせの検証

照合の変更、単一値の配列、表示用の変換が一緒に使えるかを調べる。生成したビューで保存した項目を Reflection のビューでも復元し、選んだ値と並び、変更件数、画面・Markdown・HTML の金額を検査する。さらに、生成経路だけでも Native AOT で利用できることを条件とする。

```sh
dotnet run --project tests/StructuralView.ViewKeys -c Release -f net10.0
dotnet run --project tests/StructuralView.ViewKeys -c Release -f net11.0
python3 eng/verify.py --aot
```

[明細のキー](../ViewKeys/README.md) ・ [金額の配列](../ScalarSequences14/README.md) ・ [独自画面への出力](../DisplayView/README.md)

生成と Reflection で .NET 10・11 の期待値が一致した。生成経路で一覧を文字列指定する方法では、Native AOT で IL2026 と IL3050 が発生した。一覧とその中の配列に生成した型付きの指定を使うと、警告を抑制せずに Linux x64 のネイティブ実行でも同じ 4 行と注記が得られた。

検証案のままでは `line.Repeat(fields.Lines.Fees)` と `fees.ByIndex(1).Get(fees.Element.Field<int>())` が必要になる。元のモデルの宣言が位置照合で、後からキーを設定したときに限り、生成された短い書き方が使えないためである。製品化の前にこの組み合わせと、キーの照合規則を変えたときの復元を検討する。
