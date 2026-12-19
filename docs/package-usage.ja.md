# 入れ子の要素を ID で追い、変更を出力する

[English](package-usage.md) ・ [ガイド一覧](README.ja.md)

一覧の並びが変わっても、同じ要素を比較するには安定した ID を使います。ここでは新しいアプリを作り、注文の明細を ID で選んで変更を帳票に出します。設定の復元も試せます。[属性で比較と表示を試す](quick-start.ja.md)

[ブラウザーで試す](https://immutive.github.io/StructuralView/ja/playground/?case=48&value=50)場合は、変更後の単価を 75 にしてみましょう。ID で追うと移動した明細 7 の単価は 75 です。先頭には単価 20 の明細 8 があります。

.NET 10 または 11 の SDK を使います。[NuGet.org の StructuralView v0.4.0](https://www.nuget.org/packages/Immutive.StructuralView/0.4.0) には本体と C# 14 用のソース生成器が入っています。

## 新しいアプリに追加する

空の作業ディレクトリを作り、以下のコマンドはすべてそこで実行します。

```sh
dotnet new console --name OrderGuide --no-restore
dotnet package add Immutive.StructuralView --project OrderGuide --version 0.4.0 --source https://api.nuget.org/v3/index.json
```

[GitHub の配布物](overview.ja.md#公開版を追加する)や[ソースから作成したパッケージ](overview.ja.md#ソースからパッケージを作る)を使う場合は、`Immutive.StructuralView.0.4.0.nupkg` を `./packages` に置き、`--source` の後ろの URL を `./packages` に替えてください。

<a id="明細を-id-で選ぶ"></a>

## 要素を ID で選ぶ

初回は引数なしで実行します。`schema.Select(Order.StructureFields.Lines.ByKey(7).UnitPrice)` は移動後も明細 7 を追います。`selected.Compare(before, after)` で 100 → 50 の変更を 1 件検出します。一致する明細も選んだ項目も変更も 1 件なので、結果に `Single()` を使えます。件数が変わる場合は列挙します。

`args.Length == 2` の処理は[次の演習](#再起動後に選択を復元する)でだけ実行します。保存した定義と選択を読み込みます。どちらの実行でも同じ Markdown を表示し、`order.html` を書き出します。

`OrderGuide/Program.cs` の内容を次のコードで置き換えます。変更後の注文では明細 7 が 2 番目に移り、明細 8 の金額も変わります。明細 7 だけを選ぶので、変更は 1 件です。

```csharp
using System.Globalization;
using Immutive.StructuralView;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);
var schema = Order.StructureSchema;
// Follow a unique ID because the line can move.
// 明細の位置が変わるので、一意な ID で追跡する。
var selected = schema.Select(Order.StructureFields.Lines.ByKey(7).UnitPrice);
if (args.Length == 2)
{
    // Check the saved definition before restoring a selection on the current schema.
    // 保存時の定義と照合してから、現在のスキーマで選択を復元する。
    var previous = StructureDefinitionSnapshot.FromJson(File.ReadAllText(args[0]));
    if (previous.Compare(schema.ExportStructure(type => type.Name)).Count != 0)
        throw new InvalidDataException("定義が変わりました。選択内容を確認してください。");
    selected = schema.RestoreSelection(File.ReadAllText(args[1]));
}

var before = new Order([new(7, 100m), new(8, 25m)]);
var after = new Order([new(8, 40m), new(7, 50m)]);
var result = selected.Compare(before, after);
var value = result.After.Values.Single();
if (value.Status != StructureValueStatus.Present || value.Value is not 50m ||
    schema.RestoreSelection(selected.SaveSelection()).Read(before).Values.Single().Value is not 100m)
    throw new InvalidOperationException("復元した明細の単価を確認してください。");
var change = result.Changes.Single();
if (change.Kind != StructureChangeKind.Modified || change.Path[1].Key is not 7 ||
    change.Before?.Value is not 100m || change.After?.Value is not 50m)
    throw new InvalidOperationException("明細 7 の単価を確認してください。");

var ja = CultureInfo.GetCultureInfo("ja-JP");
var screen = result.ForDisplay(new() { UICulture = ja, Culture = ja, PathSeparator = "・" });
Console.Write(screen.RenderMarkdown());
File.WriteAllText("order.html", screen.RenderHtml());

[GenerateStructureSchema("orders")]
public sealed record Order([property: StructureDisplayName("明細")] Line[] Lines);

public sealed record Line(
    [property: StructureSchemaKey] int Id,
    [property: StructureSchemaMemberId("price"), StructureDisplayName("単価")] decimal UnitPrice);
```

```sh
dotnet run --project OrderGuide -c Release --no-restore
```

[図の左側](order-view.ja.svg)の `Select` までは注文データを使いません。右側の `Compare` で得た一つの比較結果を `ForDisplay` で書式化します。`RenderMarkdown` と `RenderHtml` は画面に表示した名前と金額を再利用します。入力は結果を使い終えるまで変更しないでください。

`selected.SaveSelection()` が返す文字列を保管し、同じ定義に `schema.RestoreSelection(saved)` で復元します。変更がないときも、結果の `After.Values` から単価を読めます。明細自体が見つからない場合は `StructureValueStatus.Missing`、型を `decimal?` にして単価が未入力の場合は `Present` で値が null になります。[変更のない注文や欠損を含む実行例](../eng/first-use/Reference.cs)

## 出力を確認する

標準出力に次の Markdown が出ます。明細の一覧自体と明細 7 自体には追加や削除がなく、その子の単価が変わっています。

```markdown
| 項目 | 変更前 | 変更後 | 差分 |
| --- | --- | --- | --- |
| 明細 | *グループ* | *グループ* | 変更なし |
| 明細・7 | *グループ* | *グループ* | 変更なし |
| 明細・7・単価 | 100 | 50 | 変更 |
```

作業ディレクトリの `order.html` には次の HTML 断片が入ります。再実行すると同じファイルを上書きします。

```html
<table><thead><tr><th scope="col">項目</th><th scope="col">変更前</th><th scope="col">変更後</th><th scope="col">差分</th></tr></thead><tbody>
<tr><th scope="row">明細</th><td><em>グループ</em></td><td><em>グループ</em></td><td>変更なし</td></tr>
<tr><th scope="row">明細・7</th><td><em>グループ</em></td><td><em>グループ</em></td><td>変更なし</td></tr>
<tr><th scope="row">明細・7・単価</th><td>100</td><td>50</td><td>変更</td></tr>
</tbody></table>
```

<a id="保存した選択から同じ明細を開く"></a>

## 再起動後に選択を復元する

移行例を試す場合だけ、[定義](../tests/SelectionContracts/Fixtures/order-definition.json)と[選択](../tests/SelectionContracts/Fixtures/order-selection.json)の JSON を作業ディレクトリに保存します。GitHub で開いた場合はファイルの内容をそのままダウンロードしてください。

```sh
dotnet run --project OrderGuide -c Release --no-restore -- order-definition.json order-selection.json
```

この例では C# の名前が `UnitPrice` で、保存に使う項目 ID は `price` です。定義に差がないことを確認してから選択を復元すると、同じ Markdown と HTML が出ます。実際のアプリでは型に安定した識別子を使い、規則の変更も確認してください。[定義や計算式が変わった場合](restart.ja.md) ・ [保存形式ごとの復元条件](upgrade-0.2.ja.md)

## 実行できないとき

| 症状 | 確認すること |
|---|---|
| 復元時にパッケージが見つからない | `packages` の位置、nupkg の版、実行ディレクトリを確認します。`--source` はこの復元で使うパッケージの取得元を限定します。 |
| `Order.StructureSchema` を参照できない | `dotnet --version` で SDK を確認し、モデル側のパッケージ参照と `[GenerateStructureSchema("orders")]` を確認します。モデルが別の名前空間にある場合は、その名前空間も読み込みます。[診断の対処](../src/StructuralView.Generator/README.ja.md) |
| 定義の変更または復元エラー | 元の JSON を残し、保存した ID や照合規則と現在の定義を比べます。[復元できない項目の特定](keys.ja.md) |

この例は日本語で出力します。英語の項目名と日本語の項目名を切り替える場合は、固定の `StructureDisplayName` を翻訳可能な定義に変えます。[言語ごとの表示名](display-defaults.ja.md) ・ [英語の出力を試す](../skills/structuralview/SKILL.ja.md)

## 検証記録

[エージェント向け手順](../skills/structuralview/SKILL.ja.md)は、モデルと利用側を別のプロジェクトにして同じ明細を比較します。そちらのコードはこのページのコードと独立して実行できます。

| パッケージ | SDK | このページの手順 | エージェント向けの手順 |
|---|---|---|---|
| 0.4.0 | 10.0.405 | 1 件。保存した選択でも上の Markdown と HTML に一致 | 明細 7 の単価 100 → 50。再表示と欠損を確認 |
| 0.4.0 | 11.0.101 | 1 件。保存した選択でも上の Markdown と HTML に一致 | 明細 7 の単価 100 → 50。再表示と欠損を確認 |

パッケージの取得先をローカルフォルダーに限定し、モデルの宣言、必要な名前空間、生成プロパティを使うコードを各手順に含めました。パッケージの README では日英のオンラインガイドの URL を確認し、それ以外のリンクがパッケージの作成元と同じコミットの資料を指すことを確かめます。この検査はオフラインで実行できます。

開発時はリポジトリのルートで `python3 eng/verify_usage.py path/to/Immutive.StructuralView.0.4.0.nupkg` を実行すると、[検証スクリプト](../eng/verify_usage.py)が SDK と手順ごとに作業場所とパッケージキャッシュを分けて確認します。

手元のデータに固定 ID がなければ、設定を保存する前に[要素の照合方法を選びます](keys.ja.md)。
