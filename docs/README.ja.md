# StructuralView 利用ガイド

**Define once. View anywhere.**

[English](README.md) ・ [公式サイト](https://immutive.github.io/StructuralView/ja/) ・ [オンラインガイド](https://immutive.github.io/StructuralView/ja/docs/)

- [属性で試す · v0.4.0](quick-start.ja.md)
- [構築済みのモデルを検証する · 開発版](editing.ja.md#構築済みのモデルを検証する)
- [下書きを編集・検証する · 開発版](editing.ja.md)

API 名で探す · [コア](public-types.ja.md) · [検証・編集・UI](editing.ja.md#パッケージを選ぶ)

[注文の比較](https://immutive.github.io/StructuralView/ja/playground/)とレポートは **v0.4.0** で試せます。下書きの編集と入力検証は開発版の [Playground](https://immutive.github.io/StructuralView/ja/playground/?edit=draft) で動きます。[パッケージの導入](overview.ja.md#公開版を追加する) ・ [v0.3.0 からの更新](compatibility.ja.md#v030-から更新する) ・ [旧版のガイド](https://github.com/Immutive/StructuralView/blob/v0.3.0/docs/README.ja.md)

<a id="どこまで読めばいい"></a>

## 一度の比較で日英のレポートを作る

初めてなら、[入門のアプリ](quick-start.ja.md)を動かし、[同じ入力で見方を変える図](concepts.ja.md)を試してから、[手元の型に合う定義方法](schema-sources.ja.md)を選べます。属性で生成した定義が目的に合えば、入門だけで使い始められます。

[サンプル一式](https://immutive.github.io/StructuralView/assets/FirstView.zip)を展開し、`dotnet run` で実行できます。

1. [属性でモデルを宣言する](quick-start.ja.md#モデルを宣言して変更前後を比べる)　スキーマ全体を一度だけ比較します。
2. [項目名を翻訳する](quick-start.ja.md#リソースで項目名を翻訳する)　英語と日本語の名前を .resx に用意します。
3. [結果を確認する](quick-start.ja.md#実行結果を確認する)　同じ比較結果から、現在の設定と変更点をそれぞれ日英で表示します。

## やりたいことから探す

- **差分**　[並べ替えた要素を照合する](keys.ja.md) → [比較範囲を決める](selection.ja.md)
- **帳票**　[表示名と言語を決める](display-defaults.ja.md) → [表に出力する](rendering.ja.md)
- **設定の復元**　[保存した選択を戻す](restart.ja.md) → [定義の変更に対応する](stable-ids.ja.md)
- **既存クラス**　[属性のない型を使う](views.ja.md#属性が一つもないモデルを使う) → [型ごとの規則を決める](type-rules.ja.md)

| 目的 | 最初に読むページ |
|---|---|
| 自分のアプリに合うか判断する | [適用条件と導入手順](adoption.ja.md) ・ [他の実装との比較](../benchmarks/Competitors/README.ja.md) |
| スキーマを定義する | [属性・リフレクション・コードの使い分け](schema-sources.ja.md) ・ [項目の選択と拡張](first-schema.ja.md) ・ [定義と値の違い](views.ja.md) ・ [入れ子](generated-shapes.ja.md) ・ [型の規則](type-rules.ja.md) |
| 計算項目を追加する | [一か所で使う](extensions.ja.md) ・ [複数の一覧で使う](bulk-pricing.ja.md) ・ [値を再利用する](../examples/ViewComposition/PricedLine.cs) |
| 一覧の要素を追う | [要素を ID で追う](package-usage.ja.md) ・ [キーと位置の違い](keys.ja.md) ・ [配列の添字](sequences.ja.md) |
| 比較する範囲を決める | [項目を選ぶ](selection.ja.md) ・ [要素を絞り込む](filters.ja.md) |
| 表示だけを変える | [図で試す](concepts.ja.md) ・ [変更を隠す](display.ja.md) ・ [翻訳](display-defaults.ja.md) ・ [要素の表示名](collection-display.ja.md) |
| レポートを作る | [配置と出力形式](rendering.ja.md) ・ [コードと結果](overview.ja.md) |
| 設定を復元する | [再起動後の復元](restart.ja.md) ・ [DB の列](selection-parts.ja.md) ・ [固定 ID](stable-ids.ja.md) |
| 動くコードを探す | [利用場面別の例](use-cases.ja.md) ・ [実務に沿った例](workflows.ja.md) |

<a id="最初に決めること"></a>

## 入力と見方を分ける

画面に出す項目を減らしても、監査ログにはすべての変更を残したいとします。表示ごとに保存用の型を作る必要はありません。

1. アプリは変更前後の[不変かつ非循環のデータ](../tests/ChangeReuse/ImmutableInputs.cs)を用意します。
2. [スキーマ](design.ja.md)に、読み取れる項目と要素の照合方法を定めます。項目はツリーを構成します。
3. `Compare` で全体を比較します。特定の用途で必要なときだけ、先に[比較する項目](order-view.ja.svg)を絞ります。今の値だけを読むなら [`Read`](tree.ja.md) を使います。
4. 監査ログには比較結果を使い、画面では [`ForDisplay` で必要な変更だけを表示](display.ja.md)します。表示を変えても比較をやり直す必要はありません。

## 困ったとき

- **生成した項目が見えない**　[モデル側の参照](../skills/structuralview/SKILL.ja.md)、C# 14、[生成器の診断](../src/StructuralView.Generator/README.ja.md)を確認します。
- **変更が見つからない**　[入力の書き換え](design.ja.md)、[欠損](../examples/OrderReview/Adjustments.cs)、[値のエラー](price-recovery.ja.md)を確認します。
- **設定を復元できない**　元の設定を残し、[失敗した指定を特定](../examples/OrderReview/SavedScreens.cs)します。
- **旧版を使っている**　[v0.2.0・v0.3.0 からの移行](compatibility.ja.md) ・ [v0.1.0 からの移行](upgrade-0.2.ja.md)

## サンプルを手元で動かす

<details>
<summary>.NET 10・11 用のソースと実行コマンド</summary>

両方の SDK を用意し、[global.json](../global.json) があるディレクトリで実行します。最初のコマンドは `artifacts/example` の同名ファイルを上書きします。各例で `net11.0` も指定できます。

- [OrderReview](../examples/OrderReview/Program.cs) ・ [入力](../tests/OrderExample/Order.cs) ・ [配置](../examples/OrderReview/OrderLayouts.cs) ・ [表](../examples/OrderReview/tables.md)
- [OrderTree](../examples/OrderTree/Program.cs) ・ [期待するツリー](../examples/OrderTree/order.txt)
- [ViewComposition](../examples/ViewComposition/Program.cs)

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0 -- artifacts/example
dotnet run --project examples/OrderTree -c Release -f net10.0
dotnet run --project examples/ViewComposition -c Release -f net10.0
```

</details>

## 動作の根拠を調べる

[検証手順と Native AOT](verification.ja.md) ・ [配布物](distribution.ja.md) ・ [組み合わせ](combination-tests.ja.md) ・ [表示順](quality.ja.md) ・ [検証の限界](assurance.ja.md) ・ [性能測定](../benchmarks/README.ja.md)
