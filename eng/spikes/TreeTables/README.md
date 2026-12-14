# 一度比較した注文をツリーでも表でも表示する

[7 通りの出力](orders.md)　｜　[実行コード](../../../tests/RenderContracts/TreeTables.cs)　｜　[検討事項 #24](https://github.com/Immutive/StructuralView/issues/24)

明細 7 の単価は半分になり、数量は 2 倍になった。小計は同じだ。明細 8 の数量は同じだが、単価と小計が変わった。比較で検出する変更は合計 4 件になる。

## 比較する前に項目を選ぶ

```csharp
var all = Order.StructureFields.Lines.All();
var view = Order.StructureView.Select(all.UnitPrice, all.Quantity, all.Subtotal);
var result = view.Compare(OrderCase.Before(), OrderCase.After());
```

明細ごとに単価・数量・小計がある。定義も、具体的な値を持つ `result.Before.Root` と `result.After.Root` もツリーとしてたどれる。キーで対応付けた要素の位置と比較の意味は、表示する媒体や配置に依存しない。

## 出力時に配置を指定する

```csharp
var tree = style with { Layout = StructureLayout.Tree };
var grouped = style with { Layout = StructureLayout.Grouped };
var flat = style with { Layout = StructureLayout.Flat };
var vertical = flat with { TableShape = StructureTableShape.Long };
var wide = flat with { TableShape = StructureTableShape.Wide };
```

| 読みたい内容 | 使う操作 |
|---|---|
| 変更後の親子関係 | `result.After.RenderMarkdown(tree)` |
| グループごとの見出しと表 | `result.After.RenderHtml(grouped)` |
| 全項目を親からの名前で一覧 | `result.After.RenderHtml(flat)` |
| 明細ごとに単価・数量・小計を横に並べる | `result.After.RenderHtml(wide)` |
| 単価の前後を同じセルの中で見比べる | `result.RenderMarkdown(wide)` |
| 変更のあった項目だけを縦に並べる | `result.RenderMarkdown(vertical with { DifferencesOnly = true })` |

`style` の表示言語、数値の書式、順序、非表示はそのまま使える。表の指定はツリー表示に影響しない。複数の一覧や入れ子は別の表に分け、要素同士を掛け合わせない。

## 設計の検証

- 生成した注文を比較し、同一結果から Markdown と HTML を作る。切り替えた後も 4 件の元の変更を再利用する。翻訳名が重複しても値が上書きされないことと、出力先に応じた文字のエスケープを検査する。
- 試作では単一値の位置を元のメンバー経路で区別する。横持ちでは変更のない欄と非表示の欄がどちらも「未投影」になる場合がある。情報を出してよい値と区別できるまで、値を再取得して埋めない。
- 縦持ちもいったん全件を保持する。製品化する場合は、縦持ちで不要な全件保持と、大きな表の列数・割当量を検査する。同じ列に要素ごとに異なる表示名を指定する場合の規則も未確定。
- `StructureTableShape` はレンダリングにだけ使う検証案。論理構造の型に行と列は追加していない。

```sh
dotnet run --project tests/RenderContracts -c Release -f net10.0 -- --write eng/spikes/TreeTables
```
