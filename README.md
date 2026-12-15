# StructuralView

StructuralView は、.NET のデータから必要な項目を選び、値を取得・比較して、複数の言語や形式で表示するライブラリです。注文の例では、一度の比較で購入者向けの日本語の表と、配送担当者向けの英語の表を作ります。

[注文の実行例](examples/OrderReview/Program.cs)　｜　[ツリーと表の 8 通りの表示例](examples/OrderReview/tables.md)　｜　[性能の測り方](benchmarks/README.md)　｜　[開発状況](https://github.com/Immutive/StructuralView/milestone/4)

> このページは v0.3 の開発版向けです。配布中のパッケージには [v0.2.0 の利用ガイド](https://github.com/Immutive/StructuralView/blob/v0.2.0/README.md)を参照してください。v0.1.0 から更新する場合は[移行手順](docs/upgrade-0.2.md)も確認してください。

## プロジェクトに追加する

[GitHub Releases の v0.2.0](https://github.com/Immutive/StructuralView/releases/tag/v0.2.0) から `Immutive.StructuralView.0.2.0.nupkg` を取得します。パッケージにはライブラリと C# 14 用のソース生成器が含まれます。

.NET 10 以降のプロジェクトで、ファイルを展開せずにローカルの NuGet ソースに置きます。例えばプロジェクト直下に `packages` フォルダーを作り、プロジェクトの `NuGet.Config` の `<packageSources>` に次の 1 行を追加します。

```xml
<add key="StructuralView" value="./packages" />
```

配布版を追加するにはプロジェクトのディレクトリで次を実行します。開発版の例は[リポジトリから直接実行](#手元で動かす)できます。

```sh
dotnet package add Immutive.StructuralView --version 0.2.0
```

利用側では `using Immutive.StructuralView;` を指定します。[コーディングエージェント向けの手順](skills/structuralview/SKILL.md)も利用できます。

## 注文のどこが変わったか

送料と、明細 7 の単価と小計を確認します。単価が半分になり、数量が倍になったので、小計は変わりません。明細 8 にも変更がありますが、今回の対象は明細 7 だけです。

| 項目 | 変更前 | 変更後 | 判定 |
|---|---:|---:|---|
| 送料 | 1,200.00 | 1,500.50 | 変更 |
| 明細 7 の単価 | 100 | 50 | 変更 |
| 明細 7 の小計 | 100 × 1 | 50 × 2 | どちらも 100 |

### 比較する項目を決める

[注文モデル](tests/OrderExample/Order.cs) では、`Order` に `[GenerateStructureSchema("orders")]` を、各明細の `Id` に `[StructureSchemaKey]` を指定しています。C# 14 の静的拡張プロパティを使うため、モデルに `partial` は不要です。別の名前空間から使うときは `using OrderExample;` でモデルの名前空間を読み込みます。[明細の識別と項目名を分ける例](docs/tree.md#明細の識別と項目名を分ける) では、項目の ID、表示名、除外する項目も指定します。

`Order.StructureSchema` は、注文をどう読み、どう比べるかを定めた **スキーマ** です。`Order.StructureFields` から項目を選ぶと、対象を絞った別の `StructureSchema<Order>` ができます。注文のデータはまだ必要ありません。

```csharp
var schema = Order.StructureSchema;
var fields = Order.StructureFields;
var line = fields.Lines.ByKey(7);
var selected = schema.Select(fields.Shipping.Cost, line.UnitPrice, line.Subtotal);
```

`ByKey(7)` を `All()` に変えると全明細が対象になります。位置で照合する一覧では `ByIndex(0)` が先頭です。[スキーマの仕組みと属性を使わない例](docs/views.md)

商品コードをキーにした `Dictionary<string, Product>` なら、`Stock.StructureFields.Products.ByKey("A").Price` で商品 A の販売価格だけを選べます。[価格表と出荷対象の集合を比較する例](docs/keys.md#商品コードで価格表と出荷対象を調べる)では、辞書と `HashSet` の両方を使います。

### 注文を一つ読む

```csharp
StructureTree tree = selected.Read(after);
```

`StructureTree` は、この注文の **値のツリー** です。`tree.Root` から配送と明細の枝をたどれます。`tree.Values` なら選択した順に送料 1,500.50、単価 50、小計 100 を取得できます。

### 二つの注文を比べる

```csharp
var comparison = selected.Compare(before, after);
```

`comparison.Changes` に、明細 7 の単価と送料の変更が含まれます。比較と表示の両方が必要なときは、最初から `Compare` を使います。`comparison.Before` と `comparison.After` はそれぞれ `StructureTree` なので、`Read` を別に呼ばずに左右の値を使えます。

## 同じ変更を日本語と英語で表示する

```csharp
var ja = CultureInfo.GetCultureInfo("ja-JP");
var en = CultureInfo.GetCultureInfo("en-US");
var japanese = new StructureStyle { UICulture = ja, Culture = ja, PathSeparator = "・" };
var english = new StructureStyle { UICulture = en, Culture = en };
var markdown = comparison.RenderMarkdown(japanese);
var html = comparison.RenderHtml(english);
```

| 項目 | 変更前 | 変更後 | 差分 |
| --- | --- | --- | --- |
| 明細 | *グループ* | *グループ* | 変更なし |
| 明細・7 | *グループ* | *グループ* | 変更なし |
| 明細・7・単価 | 100 | 50 | 変更 |
| 配送 | *グループ* | *グループ* | 変更なし |
| 配送・送料 | 1,200.00 | 1,500.50 | 変更 |

グループの「変更なし」は、そのグループ自体に追加・削除や並べ替えがなかったことを表します。子の値の変更は子の行で確認できます。[英語の HTML 断片](examples/OrderReview/order.html) も同じ結果から作っています。

### 表示言語と数値書式を別々に選ぶ

[注文モデル](tests/OrderExample/Order.cs) では、.NET 標準の `Display` で親項目と子項目のリソース名を指定し、`DisplayFormat` で送料を小数点以下 2 桁にそろえます。

| 表示言語 | 数値書式 | 項目 | 変更前 | 変更後 |
|---|---|---|---:|---:|
| ja-JP | ja-JP | 配送・送料 | 1,200.00 | 1,500.50 |
| en-US | en-US | Delivery / Shipping fee | 1,200.00 | 1,500.50 |
| ja-JP | de-DE | 配送・送料 | 1.200,00 | 1.500,50 |

1 行目と 3 行目は、表示言語を日本語にしたまま、数値の桁区切りと小数点だけを切り替えた例です。

## バージョンと互換性

保存した選択は [一覧の照合方法と規則 ID](docs/keys.md#保存した選択を復元する) を検査して復元します。両方で規則 ID が未指定の場合、同じ意味かどうかはアプリで確認してください。保存形式 1 の `ByKey` と `All` は当時の規則を確認できないため、選択し直す必要があります。

v0 系では、使い勝手や設計の見直しに伴い、公開 API や動作を変更することがあります。利用するバージョンを固定し、更新時に[変更点と移行方法](https://github.com/Immutive/StructuralView/issues?q=is%3Aissue+label%3Abreaking-change)を確認してください。

v1.0.0 からは [Semantic Versioning](https://semver.org/lang/ja/) に従い、公開 API の後方互換性を維持します。互換性を保つ機能追加ではマイナーバージョン、修正ではパッチバージョンを上げます。互換性を損なう変更はメジャーバージョンを上げるときに限ります。

## 手元で動かす

.NET 10 と 11 の SDK を用意して、リポジトリのルートで実行します。出力先のディレクトリを指定すると、Markdown と HTML を保存します。

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0 -- artifacts/example
```

[Reflection と自作のツリー表示](docs/tree.md)　｜　[項目選択と結果の使い分け](docs/selection.md)　｜　[配列の金額を選ぶ](docs/sequences.md)　｜　[表示設定と検索の例](docs/display.md)　｜　[検証手順](docs/verification.md)

> 入力は結果を使い終えるまで変更しないでください。取得した値と例外は同じ評価の中で共有されます。
