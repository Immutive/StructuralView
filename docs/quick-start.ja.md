# 属性から日英のレポートと差分を作る

[English](quick-start.md) ・ [ガイド一覧](README.ja.md)

C# のモデルと翻訳リソースを宣言すると、入れ子や一覧を含むツリー全体のスキーマが自動生成されます。一度比較すれば、現在の設定と変更点をそれぞれ英語と日本語で表示できます。

[FirstView のサンプル一式](https://immutive.github.io/StructuralView/assets/FirstView.zip)を展開し、`FirstView.csproj` のあるフォルダーで `dotnet run` を実行します。.NET 10 または 11 の SDK と**配布版 v0.4.0** を使います。[実行結果を確認する](#実行結果を確認する)か、以下の手順で同じアプリを作れます。

## パッケージを追加する

この例の対象は `net10.0` または `net11.0` です。生成された項目には C# 14 以降を使います。追加する前に[対象と SDK の組み合わせ](overview.ja.md)を確認してください。

空のフォルダーでコンソールアプリを作り、[NuGet.org から StructuralView](https://www.nuget.org/packages/Immutive.StructuralView/0.4.0) を追加します。ソース生成器も一緒に入ります。

```sh
dotnet new console --name FirstView --no-restore
dotnet package add Immutive.StructuralView --project FirstView --version 0.4.0 --source https://api.nuget.org/v3/index.json
```

手元のファイルを使う場合は、[Immutive.StructuralView.0.4.0.nupkg](https://github.com/Immutive/StructuralView/releases/download/v0.4.0/Immutive.StructuralView.0.4.0.nupkg) を `./packages` に保存し、`--source` の後ろの URL を `./packages` に替えてください。

<a id="単価を選んで比べる"></a>

## モデルを宣言して変更前後を比べる

**変更前と変更後のデータをそれぞれ固定します。** 入力全体を非循環に保ち、結果を使い終えるまで子や配列も変更しません。`record` の `with` は子を共有することがあります。`Compare` は必要になった時点で値を読み、再利用します。過去の状態を保存するのはアプリの役割です。[編集用のデータをコピーする例](overview.ja.md#編集中のデータを比較用にコピーする)

`FirstView/Program.cs` を次の内容に置き換えます。アプリ名は単一値（`Scalar`）、制限はグループ（`Group`）、ノードの一覧は繰り返し（`Repeated`）です。`App` に付けた属性から、この 3 種類の枝が生成されます。ノードには並べ替えても変わらない ID を使います。

```csharp
using System.Collections.Immutable;
using System.Globalization;
using FirstView;
using Immutive.StructuralView;

[assembly: StructureDisplayResource(typeof(Labels))]

var before = new App("prod", new(30), [new("web", 80), new("db", 5432)]);
var after = before with
{
    Limits = new(60),
    Nodes = [new("web", 443), new("db", 5432)]
};

var diff = App.StructureSchema.Compare(before, after);
foreach (var language in new[] { "en", "ja" })
{
    var culture = CultureInfo.GetCultureInfo(language);
    var style = new StructureStyle { UICulture = culture };
    var current = diff.After.RenderMarkdown(style);
    var changes = diff.RenderMarkdown(style);
    Console.WriteLine(current);
    Console.WriteLine(changes);
}

[GenerateStructureSchema("app")]
record App(string Name, Limits Limits, ImmutableArray<Node> Nodes);
record Limits(int Timeout);
record Node([property: StructureSchemaKey] string Id, int Port);

namespace FirstView { public static class Labels; }
```

`Compare` は既定でスキーマ全体を比較します。`diff.After` から現在の設定をすべて表示でき、`diff` からは変更点を表示できます。今の値だけが必要なら `App.StructureSchema.Read(after)` を使えます。対象を絞るときは[項目を選択](selection.ja.md)します。

## リソースで項目名を翻訳する

`[assembly: StructureDisplayResource(typeof(Labels))]` は、このアセンブリで使うリソースをまとめて指定します。次の二つのファイルを `Program.cs` と同じ場所に保存します。キーは型名とプロパティ名を `_` でつないだものです。`FirstView.Labels` はプロジェクトの名前空間とファイル名に対応します。表の見出しと変更の種類は StructuralView が翻訳します。

**`Labels.resx`**

```xml
<?xml version="1.0" encoding="utf-8"?>
<root>
  <data name="App_Name"><value>Name</value></data>
  <data name="App_Limits"><value>Limits</value></data>
  <data name="App_Nodes"><value>Nodes</value></data>
  <data name="Limits_Timeout"><value>Timeout (s)</value></data>
  <data name="Node_Id"><value>ID</value></data>
  <data name="Node_Port"><value>Port</value></data>
</root>
```

**`Labels.ja.resx`**

```xml
<?xml version="1.0" encoding="utf-8"?>
<root>
  <data name="App_Name"><value>名前</value></data>
  <data name="App_Limits"><value>制限</value></data>
  <data name="App_Nodes"><value>ノード</value></data>
  <data name="Limits_Timeout"><value>待機時間 (秒)</value></data>
  <data name="Node_Id"><value>ID</value></data>
  <data name="Node_Port"><value>ポート</value></data>
</root>
```

## 実行結果を確認する

`FirstView` の一つ上のフォルダーで実行します。現在値の一覧には `web` と `db` の両方が出ます。比較表で変更した値は、待機時間（30 → 60 秒）と `web` のポート（80 → 443）です。親グループも表に出るので、変更の種類を確認してください。

```sh
dotnet run --project FirstView -c Release --no-restore
```

```text
- Limits — *Group*
  - Timeout (s) — 60
- Name — prod
- Nodes — *Group*
  - web — *Group*
    - ID — web
    - Port — 443
  - db — *Group*
    - ID — db
    - Port — 5432

| Item | Before | After | Change |
| --- | --- | --- | --- |
| Limits | *Group* | *Group* | Unchanged |
| Limits / Timeout (s) | 30 | 60 | Modified |
| Nodes | *Group* | *Group* | Unchanged |
| Nodes / web | *Group* | *Group* | Unchanged |
| Nodes / web / Port | 80 | 443 | Modified |

- 制限 — *グループ*
  - 待機時間 (秒) — 60
- 名前 — prod
- ノード — *グループ*
  - web — *グループ*
    - ID — web
    - ポート — 443
  - db — *グループ*
    - ID — db
    - ポート — 5432

| 項目 | 変更前 | 変更後 | 差分 |
| --- | --- | --- | --- |
| 制限 | *グループ* | *グループ* | 変更なし |
| 制限 / 待機時間 (秒) | 30 | 60 | 変更 |
| ノード | *グループ* | *グループ* | 変更なし |
| ノード / web | *グループ* | *グループ* | 変更なし |
| ノード / web / ポート | 80 | 443 | 変更 |

```

`Labels.ja.resx` で「ポート」を「ポート番号」に変えて、もう一度実行してみましょう。項目名が変わっても、検出する変更は同じ 2 件です。`UICulture` は表示言語を、`Culture` は数値や日付の書式を決めます。

## 必要な項目だけを型付きで指定する

一つのノードだけを調べたいときは、[Program.cs](#モデルを宣言して変更前後を比べる) の `var diff =` で始まる 1 行を次のコードに置き換えます。生成された項目をエディターで補完でき、キーの型や項目名の誤りはコンパイル時に分かります。現在値の一覧から `db` が消え、二つの変更は残ります。

```csharp
var fields = App.StructureFields;
var schema = App.StructureSchema.Select(
    fields.Name,
    fields.Limits.Timeout,
    fields.Nodes.ByKey("web").Port);
var diff = schema.Compare(before, after);
```

## 次に試すこと

- [同じモデルとレポートで、リフレクションと手書きの定義を試す](schema-sources.ja.md)
- [翻訳の不足や書式を確認する](display-defaults.ja.md) ・ [HTML、JSON、XML で出力する](rendering.ja.md)
- [図で見方を変える](concepts.ja.md) ・ [実行時の定義や計算項目を試す](first-schema.ja.md) ・ [要素を ID で追う](package-usage.ja.md)
- [v0.3.0 からの更新](compatibility.ja.md#v030-から更新する) ・ [Playground で並べ替えを試す](https://immutive.github.io/StructuralView/ja/playground/?case=48&value=50)
