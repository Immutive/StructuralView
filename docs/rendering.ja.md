# 変更前後の値と追加した要素を表に出す

[English](rendering.md) ・ [ガイド一覧](README.ja.md)

注文を改訂したとき、確認用の一覧では新旧の数量を一つの欄に並べ、印刷用の表では左右の列に分けられます。追加した明細を開く深さと、明細の並び順も指定できます。

## 一つの比較から Markdown と HTML を作る

[パッケージを追加](package-usage.ja.md)したコンソールアプリで、次のコードを `Program.cs` に保存して実行します。

```csharp
using System;
using System.Globalization;
using Immutive.StructuralView;

var before = new Order([new(7, 1), new(8, 3)]);
var after = new Order([new(8, 5), new(7, 2), new(9, 4)]);
var comparison = Order.StructureSchema.Compare(before, after);

var review = new StructureLayout.Flat(StructureTableShape.Long)
{
    ComparisonOrder = StructureComparisonOrder.Before,
    InlineValues = true,
    ChangedSubtreeDepth = 1
};
var style = new StructureStyle
{
    UICulture = CultureInfo.GetCultureInfo("ja-JP"),
    Culture = CultureInfo.InvariantCulture,
    Layout = review,
    Labels = new StructureLabels { InlineSeparator = "⇒", Change = "判定" }
};
var display = comparison.ForDisplay(style);
Console.WriteLine(display.RenderMarkdown());

// Reuse the formatted values and change the columns, order and depth for print.
// 表示済みの値を再利用し、印刷時だけ列と順序、展開する深さを変える。
var print = review with
{
    ComparisonOrder = StructureComparisonOrder.After,
    InlineValues = false,
    ChangedSubtreeDepth = 0
};
Console.WriteLine(display.RenderHtml(print));

[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);
public sealed record Line([property: StructureSchemaKey] int Id, int Quantity);
```

<details>
<summary>実行結果の Markdown と HTML を開く</summary>

```text
| ルート | 項目 | 値 | 判定 |
| --- | --- | --- | --- |
| ルート | Lines | *グループ* ⇒ *グループ* | 順序変更 |

### Lines

| キー | 項目 | 値 | 判定 |
| --- | --- | --- | --- |
| 7 | Quantity | 1 ⇒ 2 | 変更 |
| 8 | Quantity | 3 ⇒ 5 | 変更 |
| 9 | 値 | *欠損* ⇒ *グループ* | 追加 |
| 9 | Id | *欠損* ⇒ 9 |  |
| 9 | Quantity | *欠損* ⇒ 4 |  |

<table><thead><tr><th scope="col">ルート</th><th scope="col">項目</th><th scope="col">変更前</th><th scope="col">変更後</th><th scope="col">判定</th></tr></thead><tbody>
<tr><th scope="row">ルート</th><td>Lines</td><td><em>グループ</em></td><td><em>グループ</em></td><td>順序変更</td></tr>
</tbody></table>
<h3>Lines</h3>
<table><thead><tr><th scope="col">キー</th><th scope="col">項目</th><th scope="col">変更前</th><th scope="col">変更後</th><th scope="col">判定</th></tr></thead><tbody>
<tr><th scope="row">8</th><td>Quantity</td><td>3</td><td>5</td><td>変更</td></tr>
<tr><th scope="row">7</th><td>Quantity</td><td>1</td><td>2</td><td>変更</td></tr>
<tr><th scope="row">9</th><td>値</td><td><em>欠損</em></td><td><em>グループ</em></td><td>追加 (省略)</td></tr>
</tbody></table>
```

</details>

Markdown では明細 7、8 の順に数量の変更が「1 ⇒ 2」「3 ⇒ 5」と表示されます。明細 9 の数量も確認できます。HTML では変更後の 8、7 の順に数量を別々の列で表示し、明細 9 は追加された位置だけを表示します。どちらも明細 9 の追加は `comparison.Changes` の 1 件です。残る 3 件は、数量の変更 2 件と、明細 7 と 8 の順序変更 1 件です。

## 画面に表示した内容を再利用する

[最初の例](#一つの比較から-markdown-と-html-を作る)で再利用するのは `display = comparison.ForDisplay(style)` の結果です。`ForDisplay` が表示対象を選び、項目名・表示キー・値・翻訳を確定します。同じ結果から `RenderMarkdown`、`RenderHtml`、`WriteMarkdown`、`WriteHtml` を呼び出せます。`Render` で始まるメソッドは文字列を返します。`Write` で始まるメソッドには `TextWriter` を渡し、呼び出し元で閉じます。入力の取得、値の書式化、リソースの解決をやり直しません。単一のツリーや、比較の `display.Before` と `display.After` も出力できます。比較の片側だけを出力する場合、比較表示に含まれている範囲が対象です。

再出力では `StructureLayout` を指定して、表の形や追加した枝の展開範囲を変えられます。指定しなければ表示時の配置を使います。左右に異なるスタイルを指定した比較では、配置の既定値は変更後の設定です。表全体の見出しと注記には `ComparisonOrder` で優先する側の文言を使います。左右の項目名、値、パスの区切りはそれぞれの表示を保ちます。

言語や表示対象を変えるときは元のツリーや比較に別のスタイルを適用します。画面を作らず一度だけ出力する場合は、元のツリーや比較で `RenderMarkdown(style)` などを直接呼び出せます。

## 表示したレポートを JSON・XML に出力する

v0.4.0 から、`RenderJson` と `RenderXml` が文字列を返します。`WriteJson` と `WriteXml` は呼び出し元が管理する `TextWriter` に書き込みます。ツリーや比較から直接出力するときは `StructureStyle`、すでに表示している内容を使うときは `StructureLayout` を指定できます。次の例では同じ表示内容を 2 つの形式で出力します。

```csharp
using System.Globalization;
using Immutive.StructuralView;

var quotes = StructureSchema.Define<Quote>("quotes", b =>
    b.Scalar("Price", q => q.Price));
var style = new StructureStyle { Culture = CultureInfo.InvariantCulture, UICulture = CultureInfo.GetCultureInfo("en") };
var display = quotes.Read(new Quote(125)).ForDisplay(style);
var layout = new StructureLayout.Flat();

Console.WriteLine(display.RenderJson(layout));
using var writer = new StringWriter();
display.WriteXml(writer, layout);
Console.WriteLine(writer.ToString());

record Quote(decimal Price);
```

```text
{"blocks":[{"type":"table","columns":["Item","Value"],"rows":[["Price","125"]]}]}
<report><table><columns><column>Item</column><column>Value</column></columns><row><cell>Price</cell><cell>125</cell></row></table></report>
```

JSON は `blocks` 配列、XML はルート要素 `report` の中に、項目（名前・値・深さ）、見出し、注記、表を順番に並べます。列名が重複しても列とセルの順序を保ちます。`"125"` は書式を適用した後の文字列です。XML 1.0 で表現できない制御文字などは U+FFFD に置き換えます。

非表示にすると、その項目自体は出力されません。値を表示キーや計算、別のラベルにも使っていれば、そこには現れます。注記には非表示の変更件数が出る場合もあります。出力前にアプリでアクセス権を確認し、書き込みが失敗した場合は途中の出力を破棄してください。選択した項目を保存するには [SaveSelection](restart.ja.md) を使います。レポートから選択や元の型付きの値を復元することはできません。

[4 形式を試す](https://immutive.github.io/StructuralView/ja/playground/?case=35) ・ [C# の実行例](../site/Scenarios/Case35.cs) ・ [エスケープ・配置・非表示の検証](../tests/RenderContracts/StructuredReports.cs)

## 縦持ちと横持ちの表を見比べる

項目ごとに 1 行使うなら縦持ち、複数の要素を同じ列で見比べるなら横持ちが向いています。次の独立した `Program.cs` では変更前の注文を一度読み、`ForDisplay` で表示内容を決めます。二つの出力で変えるのは `shape` だけです。比較表で試す場合は[最初の例](#一つの比較から-markdown-と-html-を作る)の `display.RenderMarkdown(...)` に配置を渡してください。

```csharp
using System.Globalization;
using Immutive.StructuralView;

var before = new Order([new(7, 1), new(8, 3)]);
var view = Order.StructureSchema.Read(before).ForDisplay(
    new StructureStyle { UICulture = CultureInfo.GetCultureInfo("en-US") });
foreach (var shape in new[] { StructureTableShape.Long, StructureTableShape.Wide })
    Console.WriteLine(view.RenderMarkdown(new StructureLayout.Flat(shape)));

[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);
public sealed record Line([property: StructureSchemaKey] int Id, int Quantity);
```

```text
| Lines | Item | Value |
| --- | --- | --- |
| 7 | Id | 7 |
| 7 | Quantity | 1 |
| 8 | Id | 8 |
| 8 | Quantity | 3 |

| Lines | Id | Quantity |
| --- | --- | --- |
| 7 | 7 | 1 |
| 8 | 8 | 3 |
```

## 配置と展開範囲

`StructureLayout.Tree`、`Flat`、`Grouped` に共通の比較表の設定です。単一入力の出力と、`ForDisplay` で取得する表示ツリーの内容は変わりません。

| 設定 | 指定できる値と既定の動作 |
|---|---|
| `ComparisonOrder` | `After` が既定です。`Before` なら変更前の表示順を優先します。反対側だけの項目は次に対応する項目の直前に置き、対応する項目が続かなければ末尾に置きます。値の表記は常に変更前から変更後の順です。 |
| `InlineValues` | `true` なら `InlineSeparator` を使って同じ欄に表示します。横持ちの `Wide` のみ既定で `true` です。`Wide` で `false` を指定すると各項目を変更前・変更後・判定の 3 列に分けます。 |
| `ChangedSubtreeDepth` | 追加、削除、構造が変わった位置を深さ 0 とします。既定の `0` で折りたたみ、`1` で直下まで、`null` で全体を展開します。負数は指定できません。 |

深さは元の論理ツリーで数えます。たとえば追加した明細の中に配送設定があり、その中に送料があるとき、送料まで表示するには深さ 2 以上が必要です。元の比較から直接出力すると、省略した項目の書式処理は行いません。表示済みの結果から出力する場合は、すでに画面用に書式化した項目のうち出力する範囲を絞ります。

## 表の文言を翻訳する

`StructureLabels` に直接指定した文言が最優先です。未指定の文言には `ResourceResolver` を使えます。たとえばアプリの `ResourceManager` が `resources` なら、`new StructureLabels { ResourceResolver = resources.GetString }` と指定します。キーは `RenderLabels.Item` や `RenderLabels.Added` のように「RenderLabels.」にプロパティ名を続けた文字列で、言語は `UICulture` です。戻り値が null の場合は、`ja` とその地域別の言語では日本語、それ以外では英語の既定値を使います。

件数の書式には `{0}` を含めます。`CollapsedEventsFormat` は折りたたみによる省略、`HiddenChangesFormat` は非表示、`PartiallyVisibleChangesFormat` は一部だけ表示、`UnrepresentedChangesFormat` は対応する表示位置がない変更に使います。

左右のパスが異なるとき、`PathTransitionFormat` の `{0}` と `{1}` は変更前の見出しとパス、`{2}` と `{3}` は変更後の見出しとパスです。階層表示やグループ別のパス表で、優先する側に項目がない場合は `OtherPathFormat` の `{0}` に反対側の見出し、`{1}` にパスが入ります。必須の引数を省いた書式は `FormatException` になります。

[表示設定の基本](display.ja.md) ／ [配置・深さ・書式のテスト](../tests/RenderContracts/ComparisonLayout.cs)
