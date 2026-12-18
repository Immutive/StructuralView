# Editing spike (#171, P0–P3)

This branch exercises an internal prototype. No package is published. The test driver compiles
[the shared order](../../tests/OrderExample/Order.cs) and the spike sources in memory using
the real StructuralView generator. Only the positive and negative editing fixtures opt in.
The regular selection API is also compiled and executed without the editing runtime.

```sh
dotnet run --project tests/StructuralView.GeneratorTests -c Release -f net10.0
dotnet run --project tests/StructuralView.GeneratorTests -c Release -f net11.0
```

## 検証対象

- P0 [既存の注文選択](Baseline.cs)の生成文字数と結果を記録する。手書き画面との比較手順は明細 7 の単価と数量を変更し、明細 8 の後に移動、取消、再編集、小計と差分を確認する。画面での実測は P4 以降。
- P1 [手書きの再構築](Manual.cs)で、未変更と null、既定値、参照共有、部分取消、空ノードの削除を確認する。
- P2 [範囲型と非公開状態を持つ型](Models.cs)でコンストラクタと Factory を使い分ける。[誤った代入](Rejected.cs)と[曖昧なコンストラクタ](Ambiguous.cs)はコンパイル診断を検査するための負例。
- P3 [実行例](Examples.cs)では、注文の明細と ImmutableArray の行を移動・編集し、元のモデルと未変更行の参照を確認する。変更した繰り返しごとに Build で結果配列を一度確保する。

## 設計と範囲

[Runtime.cs](Runtime.cs) の Cursor は読み取り時に変更ノードを作らない。型付きの入口で受け取った値だけを辞書に保存し、元値に戻したら空の親まで取り除く。値の比較は decimal のスケールと浮動小数点のビットを保つ。独自スカラーの保存時の等価性は未対応。

[Rows.cs](Rows.cs) では元の位置を既存行の ID、セッションで一意な負数を新規行の ID に使う。並び順の配列は構造変更時だけ作る。キー検索は線形で、削除した既存キーは元に戻せるように予約する。行取消は元の位置（範囲外なら末尾）に戻す。行削除でその行の未確定値は破棄する。ランダムな操作 300 回を固定シードで参照リストと照合する。

[生成器](../../src/StructuralView.Generator/StructureSchemaGenerator.Editing.cs) は明示指定した sealed class と record class を対象とする。候補が曖昧な場合は SVGEN002。元の Schema に限り編集を開始できる。元の値を渡す Factory では状態維持の責任を実装者が持つ。コンストラクタの引数との対応は名前と型で判断するため、任意の不変条件や意味上の往復性は自動証明しない。TryBuild は検証済み候補を返すだけで、保存や基準の更新を行わない。

この段階では Runtime と属性をテスト用の同一アセンブリに組み込む。パッケージ境界を越えたアクセシビリティ、任意の型名との衝突、nullable なグループ、キーなしの行、変換済み Schema、入力文字列・エラーの UI 表示、保存失敗、速度・メモリは未検証。公開前に Playground で API を検証する。
