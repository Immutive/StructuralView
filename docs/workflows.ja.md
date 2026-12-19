# 実務に沿った例を動かす

[English](workflows.md) ・ [ガイド一覧](README.ja.md)

**SDK を入れる前に入力ごとの結果を読めます。** 実務例ではビルド時の実行記録を切り替えます。自分で C# を動かす場合は次のコマンドを使います。ブラウザーで一つの操作をその場で実行したいときは[番号付きの利用例](use-cases.ja.md)を選んでください。

まずブラウザーで[明細の選択](https://immutive.github.io/StructuralView/ja/playground/?case=17)や[レポートの出力](https://immutive.github.io/StructuralView/ja/playground/?case=35)を試せます。[利用場面別の実行例](use-cases.ja.md)では一つの判断に絞っています。複数の操作を組み合わせるときや、リソースの読み込み、Reflection による既存型の検査、ストリームへの書き出しを試すときは、以下のコンソールアプリを使ってください。

[契約料金の計算](https://immutive.github.io/StructuralView/ja/playground/?workflow=pricing)を開くか、サイトの表で「試す」を選びます。Playground では C# の全文と、サイトのビルド時に入力 1〜99 で記録した結果を確認できます。SDK を入れる前に Reflection、リソース、ZIP 出力の例を試せます。自分で実行・変更する場合は次のコマンドを使います。画面からコピーすると言語指定（`en-US` または `ja-JP`）も付きます。

## 実行する

[global.json](../global.json) で指定した SDK と .NET 10 を用意し、リポジトリのルートで実行します。`-f net11.0` でも試せます。配布版と同じ例を実行するには `v0.4.0` タグをチェックアウトします。

```sh
dotnet run --project examples/Workflows -c Release -f net10.0 -- pricing 7
```

```text
subscriptions · 40.00 EUR + 7 × 5 EUR = 75 EUR + 8 / 7 EUR tax
```

基本料金は 40 ユーロ、追加分は 1 個 5 ユーロです。税額は基本料金と追加分のそれぞれ 20% です。7 を 8 に変えると、税抜き合計は 80 ユーロになり、税額は追加分だけが変わります。

## 目的に合う例を選ぶ

`pricing` を表の名前に置き換えます。[実行プログラム](../examples/Workflows/Program.cs)はどの例でも 1〜99 の整数を受け取ります。各ファイルにはモデル、定義、入力、結果を確かめるコードがそろっています。

| 名前とコード | 操作 | 確認する結果と API の解説 |
|---|---|---|
| [explore](../examples/Workflows/Explore.cs) | 倉庫に 7 kg の出庫を依頼する | 丸める前の在庫と入荷分を使い、予備棚から補う 0.3 kg を求めます。 · [`WithKey`](views.ja.md#属性が一つもないモデルを使う) |
| [import](../examples/Workflows/Import.cs) | 米国の価格を 75 にする | 商品はコード、地域別の価格はコードと地域、掲載枠は位置で追います。 · [`AsScalar`](type-rules.ja.md#宣言型の既定とメンバーごとの例外) |
| [rules](../examples/Workflows/Rules.cs) | 登録番号 7 の選手を選ぶ | 氏名の訂正は名簿に反映し、別の選手になったときだけ交代と数えます。 · [`KeyBy`](type-rules.ja.md#一覧によって照合や要素の読み方を変える) |
| [pricing](../examples/Workflows/Pricing.cs) | 追加分の数量を変える | 基本料金と追加分は定義を共有し、税額を別々に計算します。 · [`ExtendShared`](extensions.ja.md#追加先と入力の選び方) |
| [inventory](../examples/Workflows/Inventory.cs) | 棚 A の在庫を 99 個にする | 入荷する 5 個のうち 1 個だけを収容できます。棚卸し、部品、封印、配送条件も調べます。 · [`ByCoordinate`](keys.ja.md#矩形配列のセルを座標で選ぶ) |
| [audit](../examples/Workflows/Audit.cs) | 座標から棚コードに移行する | 確認済みの対応表、数量、箱の位置、ラベルの照合規則を検査します。 · [`WithFieldId`](stable-ids.ja.md#保存から復元まで) |
| [catalog](../examples/Workflows/Catalog.cs) | 後継商品の価格を変える | 元の一覧で位置から商品を特定し、後継コードを確認してから再保存します。 · [`ExportSelection`](selection-parts.ja.md#保存する列) |
| [metadata](../examples/Workflows/Metadata.cs) | 公開用の価格表を点検する | 継承した属性を調べて掲載できる 3 項目を選び、生成と Reflection の結果を比べます。 · [`From`](schema-sources.ja.md#手元の型に合う方法を選ぶ) |
| [preview](../examples/Workflows/Preview.cs) | 空席数を 7 にする | 画面と印刷用の表で見出しや区画がどう表示されるかを調べます。 · [`WithMember`](display.ja.md#項目の表示を調整する) |
| [localization](../examples/Workflows/Localization.cs) | 北の棚の在庫を数え直す | 現場用の日本語の表と監査用の英語の表を比べます。仕入単価とエラーの詳細は監査用だけに表示します。 · [`ForDisplay`](display.ja.md#表示言語と数値書式) |
| [translation](../examples/Workflows/Translation.cs) | 送料を 7 にする | 既定の訳で補われる前に[フランス語のリソース](../tests/DisplayContracts/EstimateLabels.fr.resx)の不足を調べ、修正案をプレビューします。 · [`GetMissingTranslations`](display-defaults.ja.md#不足の検査と表示時の補完) |
| [restock](../examples/Workflows/Restock.cs) | お茶の入庫数を 5 個から 6 個に変える | 1 箱分がそろって出荷できるかを判定し、コーヒー 6 個を含む当日の合計を求めます。 · [`GetDisplayName`](display-defaults.ja.md#名前と翻訳キーを宣言する) |
| [changes](../examples/Workflows/Changes.cs) | 西ゲートの配送箱数を変更する | 運転手向けの変更表と事務所用のメモを見比べます。東ゲートは 4 箱で固定です。 · [`ForDisplay`](display.ja.md#変更を一件ずつ調べる) |
| [export](../examples/Workflows/Export.cs) | お茶を 7 個梱包する | 取り込み時の位置と梱包画面の位置を追います。メモリ上の ZIP を開き直して 4 形式の内容を確認します。 · [`WriteXml`](rendering.ja.md#表示したレポートを-jsonxml-に出力する) |

## 結果を左右する指定

- **キーが何を表すかを決めます。** 配送条件の組み合わせを一つの値として指定する `Set` と、ビットごとに指定する `Flags` は、同じ列挙型でも使い方が異なります。[配送条件を試す](https://immutive.github.io/StructuralView/ja/playground/?case=46)
- **配列を選ぶ前にグループをつなぎます。** 在庫の例では棚で定義した配列を `bins.In(local.GroupOf(dock))` で指定します。配置済みの配列にもう一度 `In` を呼ぶと例外になります。[入れ子の型](generated-shapes.ja.md)
- **ラムダが受け取る値を確認します。** `pricing` のグループに `Extend` するとルートの契約を受け取るため、`plan.Base` を参照します。繰り返しではサービスを 1 件ずつ受け取ります。[型付きの拡張](extensions.ja.md)
- **表示と保存を分けます。** 伝票番号にも小数が付くのを避けるには、価格だけに小数桁数を指定します。隠した値が別の表示名に使われる場合もあるため、最終出力も確認してください。[レポートの出力](rendering.ja.md) ・ [選択の保存](restart.ja.md)

## まとめて検査する

```sh
dotnet run --project examples/Workflows -c Release -f net10.0 -- --check
```

すべての入力で結果を確認し、最初の値でもう一度実行します。サイトのビルドでは .NET 11 でも実行します。[公開メンバーごとの参照元](../eng/ApiUsage/README.ja.md)を調べると、実行例から直接呼ぶものと、テスト、属性、生成コードで使うものを区別できます。静的な参照だけでは、どの分岐を通ったか、API が使いやすいかまでは分かりません。

結果を再現するため、例の名前、入力値、カルチャを一緒に記録します。手元の結果と異なれば[パッケージと実行環境](verification.ja.md)を確認してください。
