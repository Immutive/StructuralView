# v0.1.0 から v0.2.0 へ更新する

[English](upgrade-0.2.md) ・ [ガイド一覧](README.ja.md)

**このページは v0.1 → v0.2 の移行手順です。** v0.4 に更新する場合は、ここでコードの変更点を読み、[v0.2 以降の変更点](compatibility.ja.md#v020-から更新する)に進みます。途中版のインストールを必須とする根拠はありません。v0.1 から v0.4 への直接移行はこの手順で検証していないので、設定のコピーで試してください。

[v0.2.0 の配布ページ](https://github.com/Immutive/StructuralView/releases/tag/v0.2.0)から `Immutive.StructuralView.0.2.0.nupkg` を取得し、展開せずにローカルの NuGet ソースに置きます。モデルを定義したプロジェクトと利用側の両方で、パッケージの版を `0.2.0` にそろえます。スキーマはデータの読み方を定め、ツリーは一つの入力から得た結果を表します。

## モデルと呼び出し側を更新する

| v0.1.0 | v0.2.0 |
|---|---|
| `[GenerateStructureView("orders")]` | `[GenerateStructureSchema("orders")]` |
| `Order.StructureView`、名前の衝突時の `OrderStructure.View` | `Order.StructureSchema`、`OrderStructure.Schema` |
| `StructureView<T>`、`StructureView.From<T>`、`StructureView.Define<T>` | `StructureSchema<T>`、`StructureSchema.From<T>`、`StructureSchema.Define<T>` |
| `StructureResult` | `StructureTree` |
| `ViewId`、`ParentViewId` | `SchemaId`、`ParentSchemaId` |
| スキーマ上で項目 ID を指定する `Field`、`Group`、`Repeat` | `GetField`、`GetGroup`、`GetRepeat`。ビルダーで項目を登録する `Group`、`Repeat` はそのまま |
| `Group(..., view: child)` | `Group(..., schema: child)` |
| `StructureKey`、`StructureId`、`StructureIgnore` | `StructureSchemaKey`、`StructureSchemaMemberId`、`StructureSchemaIgnore` |
| `StructureLabel`、`StructureOrder` | `StructureDisplayName`、`StructureDisplayOrder` |

名前空間は `Immutive.StructuralView` のままです。`Order.StructureFields`、`Read`、`Compare`、標準の `Display` と `DisplayFormat` は引き続き使えます。[注文モデル](https://github.com/Immutive/StructuralView/blob/v0.2.0/tests/OrderExample/Order.cs)と[比較するコード](https://github.com/Immutive/StructuralView/blob/v0.2.0/examples/OrderReview/Program.cs)を参考に、モデルを含めて再ビルドしてください。

## 表示設定を更新する

| v0.1.0 | v0.2.0 |
|---|---|
| `Layout = StructureLayout.Auto` | `Layout` を省略するか `Layout = null` |
| `Layout = StructureLayout.Tree` | `Layout = new StructureLayout.Tree()` |
| `Layout = StructureLayout.Flat` | `Layout = new StructureLayout.Flat()` |
| `Layout = StructureLayout.Grouped` | `Layout = new StructureLayout.Grouped()` |
| `UseFullPath = false` をスタイルに指定 | 表の設定で指定。平たい表なら `Layout = new StructureLayout.Flat { UseFullPath = false }` |

同じ比較結果を[複数の配置で出力](https://github.com/Immutive/StructuralView/blob/v0.2.0/examples/OrderReview/tables.md)できます。独自の画面には `ForDisplay(style)` を使えます。

## 保存済みの設定を読み直す

1. 以前の定義と選択を残しておきます。JSON 内の `viewId` などの名前はそのままです。C# の改名に合わせて置換する必要はありません。
2. 型の変更や項目の削除を確認するには、保存した定義と現在の `ExportStructure` の結果を比較します。形式 1 の定義では照合規則 ID は未指定です。
3. `RestoreSelection` で選択を復元します。形式 1 の単一値と `ByIndex` は現在の定義と照合できます。**形式 1 に `ByKey` または `All` が含まれると、選択全体が拒否されます。** 以前の照合規則を確認できないためです。`ArgumentException` を処理し、現在のスキーマで項目を選び直します。
4. 選択内容を確認した後、`SaveSelection` で形式 2 の設定を保存します。キーの照合方法を変更するときはアプリ側で `policyId` も更新します。

v0.1.0 は形式 2 の定義と選択を読み込めません。旧版でも開く場合は、以前の設定を上書きせず、新しい設定を別に保存してください。

[同じ明細を照合する例と復元条件](keys.ja.md#保存した選択を復元する) ／ [v0.2.0 からさらに更新する](compatibility.ja.md#v020-から更新する)
