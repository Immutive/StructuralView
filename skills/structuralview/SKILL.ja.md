---
name: structuralview
description: Immutive.StructuralView を使う .NET アプリで、モデルと利用側を分けて項目を選び、値の読み取り、比較、再表示、保存した選択の移行を行うときに使います。
---

# 別のアセンブリで生成したスキーマを使う

[English](SKILL.md) ・ [ガイド一覧](../../docs/README.ja.md)

既存アプリでは対象プロジェクトの .NET、C#、パッケージの版を確認する。モデルのプロジェクトで生成された定義を利用側で参照し、モデルの名前空間と `Immutive.StructuralView` を読み込む。Native AOT では生成または手書きの定義を使う。

| プロジェクト | 参照先 | 担当する処理 |
|---|---|---|
| `Models` | NuGet パッケージ | `Immutive.StructuralView` をインポートし、公開モデルに属性を付けます。モデルをビルドすると生成器が動きます。 |
| `Review` | `Models` と同じ版のパッケージ、`Models` プロジェクト | `Models` と `Immutive.StructuralView` をインポートし、生成した項目で明細 7 の 100 → 50 を追います。 |

二つの入力を比べるには `selected.Compare(before, after)` を使います。**同じスキーマインスタンス**で別々に `Read` した結果がすでに手元にあるなら、[`CompareTrees`](../../docs/selection.ja.md#先に読み取った結果と比較する) で再利用できます。

## 新しいプロジェクトで確認する

空の作業ディレクトリで両方のプロジェクトに [NuGet.org の v0.4.0](https://www.nuget.org/packages/Immutive.StructuralView/0.4.0) を追加する。以下のコマンドはすべて同じディレクトリで実行する。

```sh
dotnet new classlib --name Models --no-restore
dotnet new console --name Review --no-restore
dotnet package add Immutive.StructuralView --project Models --version 0.4.0 --no-restore
dotnet package add Immutive.StructuralView --project Review --version 0.4.0 --no-restore
dotnet reference add Models --project Review
dotnet restore Review --source https://api.nuget.org/v3/index.json --no-http-cache
```

[ソースから作成したパッケージ](../../docs/overview.ja.md#ソースからパッケージを作る)や [GitHub の配布物](../../docs/overview.ja.md#公開版を追加する)を使う場合は、`Immutive.StructuralView.0.4.0.nupkg` を `./packages` に置き、`--source` の後ろの URL を `./packages` に替える。

`Models/Class1.cs` を置き換える。別のプロジェクトから使う注文と明細を公開し、各注文内で一意な明細 ID を指定する。

```csharp
using Immutive.StructuralView;

namespace Models;

[GenerateStructureSchema("orders")]
public sealed record Order(Line[] Lines);

public sealed record Line([property: StructureSchemaKey] int Id, decimal? UnitPrice);
```

`Review/Program.cs` を置き換える。定義を合成するときは、すべての項目を配置してから `Select` を呼ぶ。変更前後の値と出力には同じ比較結果を使う。入力全体は不変かつ非循環とする。変更前後で共有する部分も変更しない。取得・比較には安定し副作用のない関数と不変のキーを使う。

```csharp
using System.Globalization;
using Immutive.StructuralView;
using Models;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);
var schema = Order.StructureSchema;
var saved = schema.Select(Order.StructureFields.Lines.ByKey(7).UnitPrice).SaveSelection();
var selected = schema.RestoreSelection(saved);
var before = new Order([new(7, 100m), new(8, 25m)]);
var after = new Order([new(8, 40m), new(7, 50m)]);
var comparison = selected.Compare(before, after);

if (comparison.Changes.Single() is not { Kind: StructureChangeKind.Modified, Path: [_, { Key: 7 }, _] } ||
    comparison.Before.Values.Single().Value is not 100m ||
    comparison.After.Values.Single().Value is not 50m)
    throw new InvalidOperationException("選択した単価と変更件数が一致しません。");

var style = new StructureStyle { Culture = CultureInfo.InvariantCulture, UICulture = new("en-US") };
var screen = comparison.ForDisplay(style);
var price = screen.After.Values.Single();
var previous = screen.GetCounterpart(price);
if (previous?.Text != "100" || price.Text != "50" ||
    screen.RenderMarkdown() != comparison.RenderMarkdown(style) ||
    screen.RenderHtml() != comparison.RenderHtml(style))
    throw new InvalidOperationException("変更前後の表示を確認してください。");

// A missing line and a line with a null price have different statuses.
// 明細の欠損と、明細はあっても単価が未入力の場合を区別する。
var missing = selected.Read(new Order([])).Values.Single();
var empty = selected.Read(new Order([new(7, null)])).Values.Single();
if (missing.Status != StructureValueStatus.Missing ||
    empty is not { Status: StructureValueStatus.Present, Value: null })
    throw new InvalidOperationException("明細の欠損と単価の null を確認してください。");

Console.WriteLine($"{price.DisplayPath}  {previous.Text} → {price.Text}  {price.Status}");
```

```sh
dotnet run --project Review -c Release --no-restore
```

期待する出力は次の 1 行。明細の順序と明細 8 の単価も変わるが、変更は選択した明細 7 の単価の 1 件となる。

```text
Lines / 7 / UnitPrice  100 → 50  Modified
```

## 保存した選択を移行する

`SaveSelection()` が返す文字列をそのまま保管し、次回は実行可能な定義に `RestoreSelection(saved)` を呼ぶ。ID だけを独自にシリアライズすると、項目の配置や照合規則が欠ける。変更がないときでも、取得した値は `comparison.After.Values` から読める。

[移行の実行例](../../docs/package-usage.ja.md#再起動後に選択を復元する)で定義の比較と選択の復元を分ける。形式 1 の `ByKey` や `All` は照合規則を確認してから選び直す。[復元条件](../../docs/upgrade-0.2.ja.md)と[変更時の確認項目](../../docs/restart.ja.md)を参照する。
