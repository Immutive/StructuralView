# 概要とインストール

[English](overview.md) ・ [ガイド一覧](README.ja.md)

注文の変更前後で 3 項目を比較します。送料と明細 7 の単価は変わり、小計は同じです。[Playground](https://immutive.github.io/StructuralView/ja/playground/) で注文を編集するか、[実行例を手元で動かす](#手元で動かす)と確かめられます。

**入力は不変かつ非循環とします。** 訂正するときは新しい注文を作ります。子やコレクションも含め、変更のない部分はそのまま共有できます。照合に使うキーは変えず、値の取得や比較には、同じ入力で結果が変わらず、副作用のない関数を使います。[設計の理由](design.ja.md) ・ [注文を改訂する例](../tests/ChangeReuse/ImmutableInputs.cs)

## プロジェクトに追加する

公開版 **v0.4.0** には .NET 10 または 11 の SDK を使います。初めて試す場合は、[属性とリソースを使った入門](quick-start.ja.md)に沿ってモデルから実行結果まで確認できます。

| 確認する場所 | v0.4.0 の条件 |
|---|---|
| プロジェクトの対象 | パッケージに含まれるライブラリは `net10.0` 用です。利用側は `net10.0` と `net11.0` で検証しています。 |
| ビルド環境 | .NET 10 には SDK 10、.NET 11 には SDK 11 を使えます。生成した項目を使うには C# 14 以降が必要です。 |
| モデル側 | 型を宣言するプロジェクトでパッケージを参照し、`using Immutive.StructuralView;` と `[GenerateStructureSchema("snapshot")]` を追加します。 |

入れ子の一覧と設定の復元を試したい方は[ID で照合する演習](package-usage.ja.md)を参照してください。[ソースからパッケージを作る](#ソースからパッケージを作る)方法もあります。

### 公開版を追加する

[NuGet.org](https://www.nuget.org/packages/Immutive.StructuralView/0.4.0) がパッケージの取得元にある場合は、プロジェクトのディレクトリで次を実行します。他の取得元もそのまま使えます。

```sh
dotnet package add Immutive.StructuralView --version 0.4.0
```

**ローカルフォルダーから追加する場合**は、[Immutive.StructuralView.0.4.0.nupkg](https://github.com/Immutive/StructuralView/releases/download/v0.4.0/Immutive.StructuralView.0.4.0.nupkg) を展開せずに `./packages` に置きます。このフォルダーだけを使うには、上のコマンドの末尾に `--source ./packages` を付けます。他の取得元も必要なら、`NuGet.Config` にフォルダーを追加し、上のコマンドをそのまま実行します。

**v0.2.0 から更新するときは、モデルと利用側の両方を再ビルドしてください。** 本体と生成器のアセンブリ名が変わりました。[変更点と移行手順](compatibility.ja.md) ・ [v0.1.0 からの更新](upgrade-0.2.ja.md)

本体と C# 14 用のソース生成器は、それぞれの DLL にデバッグ情報を埋め込んでいます。デバッガーで Source Link を有効にすると、ビルド元のコミットにあるソースを参照できます。[配布物の確認](distribution.ja.md)

<a id="注文のどこが変わったか"></a>

### 編集中のデータを比較用にコピーする

比較したい時点で、書き換え可能な子要素も一つずつコピーします。パッケージを追加したコンソールアプリの `Program.cs` を次の内容に置き換えてください。各時点の明細を別々に作るので、その後に数量を 4 に直しても、比較結果は 2 → 3 のままです。

```csharp
using Immutive.StructuralView;
using System.Collections.Immutable;

var draft = new List<EditorLine> { new() { Quantity = 2 } };
Snapshot Freeze() => new(draft.Select(x => new Line(x.Quantity)).ToImmutableArray());
var before = Freeze();
draft[0].Quantity = 3;
var after = Freeze();
var diff = Snapshot.StructureSchema.Compare(before, after);
draft[0].Quantity = 4;
foreach (var change in diff.Changes)
    Console.WriteLine($"{change.Before?.Value} -> {change.After?.Value}");

public class EditorLine { public int Quantity { get; set; } }
[GenerateStructureSchema("snapshot")]
public record Snapshot(ImmutableArray<Line> Lines);
public record Line(int Quantity);
```

```text
2 -> 3
```

結果を読み終わるまで、入力全体を不変かつ非循環に保ちます。レコードをコピーしても子要素を共有することがあります。計算に使う外部の表も含めて、[値を固定する期間](design.ja.md)を確認してください。

## 変更した項目を調べる

[注文と変更前後のデータ](../tests/OrderExample/Order.cs)で、送料と明細 7 の単価・小計を比較します。単価が半分になり、数量が倍になったので、小計は変わりません。明細 8 は選択範囲外です。

| 項目 | 変更前 | 変更後 | 判定 |
|---|---:|---:|---|
| 送料 | 1,200.00 | 1,500.50 | 変更 |
| 明細 7 の単価 | 100 | 50 | 変更 |
| 明細 7 の小計 | 100 × 1 | 50 × 2 | どちらも 100 |

### 比較する項目を決める

![注文の定義から明細 7 の単価を選ぶと、Read は 50 を含むツリーを返し、Compare は 100 から 50 への変更を示す](order-view.ja.svg)

スキーマは単一値・グループ・繰り返しからなる**論理ツリー**です。明細が空でも項目を選べます。行や列の配置は表を出力するときに決めます。[定義と値のツリーの違い](views.ja.md)

[この例の全体](../examples/OrderReview/Program.cs)では、`Order` に `[GenerateStructureSchema("orders")]`、明細の `Id` に `[StructureSchemaKey]` を付けています。C# 14 の静的拡張プロパティを使うため `partial` は不要です。別のプロジェクトで使うときは、[モデルの名前空間も読み込みます](../skills/structuralview/SKILL.ja.md)。

```csharp
var before = OrderCase.Before();
var after = OrderCase.After();

var schema = Order.StructureSchema;
var fields = Order.StructureFields;
// Follow line 7 by ID even if it moves to a different position.
// 明細が移動しても ID 7 の単価と小計を追跡する。
var line = fields.Lines.ByKey(7);
var selected = schema.Select(fields.Shipping.Cost, line.UnitPrice, line.Subtotal);

// These are two independent examples. After a comparison, use comparison.After to read the new values.
// 単独の読み取りと比較を両方試す。比較済みなら comparison.After から同じ値を読める。
StructureTree tree = selected.Read(after);
var comparison = selected.Compare(before, after);
```

`Order.StructureFields` は型付きの選択に使います。`ByKey(7)` を `All()` に変えると全明細が対象です。位置で照合する一覧では `ByIndex(0)` が先頭です。[選択の使い分け](selection.ja.md)

<a id="注文を一つ読む"></a>

### 一つの入力から値を読む

`tree.Root` から配送と明細の枝をたどれます。`tree.Values` は選択順に送料 1,500.50、単価 50、小計 100 を返します。

<a id="二つの注文を比べる"></a>

### 変更前後の値を比べる

`comparison.Changes` は単価と送料の変更 2 件を返します。左右の値には `comparison.Before` と `comparison.After` を使います。読み取り済みのツリー同士は、同じスキーマの `CompareTrees` に渡せます。[条件から外れた単価も調べる例](selection.ja.md#先に読み取った結果と比較する)

## 同じ変更を日本語と英語で表示する

[選んだ項目を一度比較](#比較する項目を決める)して得た `comparison` を使います。単価と送料の変更を、日本語の Markdown と英語の HTML で表示します。入力の準備から出力までを[実行例の全文](../examples/OrderReview/Program.cs)で確認できます。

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

<details>
<summary>同じ比較を英語の HTML で見る</summary>

<table><thead><tr><th scope="col">Item</th><th scope="col">Before</th><th scope="col">After</th><th scope="col">Change</th></tr></thead><tbody>
<tr><th scope="row">Lines</th><td><em>Group</em></td><td><em>Group</em></td><td>Unchanged</td></tr>
<tr><th scope="row">Lines / 7</th><td><em>Group</em></td><td><em>Group</em></td><td>Unchanged</td></tr>
<tr><th scope="row">Lines / 7 / Unit price</th><td>100</td><td>50</td><td>Modified</td></tr>
<tr><th scope="row">Delivery</th><td><em>Group</em></td><td><em>Group</em></td><td>Unchanged</td></tr>
<tr><th scope="row">Delivery / Shipping fee</th><td>1,200.00</td><td>1,500.50</td><td>Modified</td></tr>
</tbody></table>

</details>

グループの「変更なし」は、そのグループ自体に追加・削除や並べ替えがなかったことを表します。子の値の変更は子の行で確認できます。[英語の HTML](../examples/OrderReview/order.html) ・ [ツリーと表の 8 通りの表示例](../examples/OrderReview/tables.md) ・ [表の配置を指定する](rendering.ja.md)

### 表示言語と数値書式を別々に選ぶ

モデルの `Display` で名前のリソースを指定し、`DisplayFormat` で送料を小数点以下 2 桁にそろえます。`UICulture` は表示言語、`Culture` は数値書式を決めます。

| 表示言語 | 数値書式 | 項目 | 変更前 | 変更後 |
|---|---|---|---:|---:|
| ja-JP | ja-JP | 配送・送料 | 1,200.00 | 1,500.50 |
| en-US | en-US | Delivery / Shipping fee | 1,200.00 | 1,500.50 |
| ja-JP | de-DE | 配送・送料 | 1.200,00 | 1.500,50 |

## 用途別の実行例

[ガイド一覧](README.ja.md)から、[辞書と集合](keys.ja.md)、[型付きの計算](bulk-pricing.ja.md)、[画面の保存と復元](restart.ja.md)、[表示の変更](display.ja.md)などを選べます。[公開型から探す](public-types.ja.md) ・ [利用場面と回帰テスト](use-cases.ja.md)

## バージョンと互換性

v0 系では公開 API や動作を変更することがあります。版を固定し、[更新時の確認事項](compatibility.ja.md)を参照してください。保存した選択を復元する前にキーや照合規則の意味が同じか確認します。形式 1 の `ByKey` と `All` は選び直す必要があります。[復元の条件](keys.ja.md#保存した選択を復元する)

v0.2.0 を引き続き使う場合は、[配布ファイル](https://github.com/Immutive/StructuralView/releases/tag/v0.2.0)と[当時の導入手順](https://github.com/Immutive/StructuralView/blob/v0.2.0/README.md)を参照してください。

## ソースからパッケージを作る

[global.json](../global.json) に合う SDK を使い、リポジトリのルートで次を実行します。このブランチでは `artifacts/packages` に `Immutive.StructuralView.0.4.0.nupkg` を出力します。

```sh
dotnet pack src/StructuralView -c Release -o artifacts/packages
```

## 手元で動かす

`examples/OrderReview` を実行するには、先に[リポジトリ](https://github.com/Immutive/StructuralView)を取得してください。ライブラリは NuGet から、実行例と入力データはリポジトリから入手できます。

.NET 10 と 11 の SDK をインストールし、リポジトリのルートで実行します。

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0 -- artifacts/example
```

`artifacts/example` に `order.md`、`order.html`、`tables.md`、`tables.html` が出力されます。同名ファイルは上書きされます。[検証手順](verification.ja.md) ・ [性能の測定](../benchmarks/README.ja.md)

## ライセンス

[MIT License](../LICENSE)　Copyright (c) 2026 Immutive
