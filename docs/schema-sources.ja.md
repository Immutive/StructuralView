# 属性・リフレクション・コードで同じスキーマを作る

[English](schema-sources.md) ・ [ガイド一覧](README.ja.md)

**スキーマの作り方を変えても、比較と翻訳のコードは共通です。** [入門のアプリ](quick-start.ja.md#モデルを宣言して変更前後を比べる)には、名前、制限値、ノードの一覧があります。待機時間を 30 秒から 60 秒に、`web` のポートを 80 から 443 に変えました。どの方法でも、この 2 件を日本語と英語で確認できます。

| 段階 | 全体を調べる | 1 項目に絞る |
|---|---|---|
| スキーマ | 名前・制限値・ノード一覧を持つツリー | 同じツリー |
| 選択（任意） | そのまま使う | `web` のポートを選ぶ |
| ビュー | 現在値と 2 件の変更 | 現在値 443 と 1 件の変更 |

## 手元の型に合う方法を選ぶ

| 手元の条件 | スキーマの作り方 | 自分で決めること |
|---|---|---|
| 型に属性を付けられる | 属性からビルド時に生成 | キーにするプロパティ。生成した項目名とキーの型をコンパイラーが検査する |
| 実行時に公開メンバーを調べたい | リフレクションで構造と属性を読む | 公開メンバーを実行時にも参照できるようにする。トリミングや Native AOT の制約を確認する |
| 既存の型に独自の規則を適用したい | C# で取得関数を組み立てる | 項目 ID、キー、翻訳との対応。コンパイラーが取得関数の型を検査する |

**3 回とも属性付きの同じ `App` を使います。** 生成器はビルド時に型の構造を検査します。`From` は実行時に公開メンバーと既存のキーや翻訳の宣言を読みます。`Define` ではコンパイラーが取得関数の型を検査します。ID、キー、訳語は自分で指定し、意図した結果になるか入力例で確認します。トリミングや [Native AOT](verification.ja.md#native-aot) を使うときは発行したアプリで検証してください。メタデータの保持が難しい場合は生成か手書きを優先します。

型に属性を加えられない場合は、[属性がないモデル](views.ja.md#属性が一つもないモデルを使う)で `From` と `WithKey` を使い、[`WithMember` で表示名を付けます](views.ja.md#表示名と書式も実行時に決める)。複数の項目に同じ規則を使う場合は[型ごとの設定](type-rules.ja.md#宣言型の既定とメンバーごとの例外)に進んでください。入門のファイルは属性による生成だけを扱います。次の一式には 3 方式が入っています。

[実行例一式をダウンロード](https://immutive.github.io/StructuralView/assets/SchemaSources.zip)して展開します。.NET 10 または 11 SDK で、`FirstView.csproj` がある場所から実行してください。入門と同じ不変の `App` と [2 つの .resx](quick-start.ja.md#リソースで項目名を翻訳する) が入っています。

```sh
dotnet run -- attributes
dotnet run -- reflection
dotnet run -- code
```

3 回とも[入門の出力](quick-start.ja.md#実行結果を確認する)と一致します。表示言語を切り替えても、同じ ID のノードを照合します。項目を絞ると、比較する範囲だけが変わります。

## スキーマだけを入れ替える

`Program.cs` で最初の引数を読み、どの方法でも `StructureSchema<App>` を作ります。最初の 2 つは `Node.Id` のキー属性とアセンブリの翻訳設定を読みます。3 つ目の [DefineApp](#取得方法と訳語のキーをコードで指定する) は両方をコードで指定します。

```csharp
StructureSchema<App> schema = args.FirstOrDefault() switch
{
    "attributes" => App.StructureSchema,
    "reflection" => StructureSchema.From<App>("app"),
    "code" => DefineApp(),
    _ => throw new ArgumentException("Choose attributes, reflection or code.")
};
```

全体を比較するときは、このまま `Report(schema, before, after)` を呼びます。入力が不変なら、言語ごとにデータを作り直す必要もありません。

```csharp
static void Report(StructureSchema<App> schema, App before, App after)
{
    var diff = schema.Compare(before, after);
    foreach (var language in new[] { "en", "ja" })
    {
        var culture = CultureInfo.GetCultureInfo(language);
        var style = new StructureStyle { UICulture = culture };
        var current = diff.After.RenderMarkdown(style);
        var changes = diff.RenderMarkdown(style);
        Console.WriteLine(current);
        Console.WriteLine(changes);
    }
}
```

`diff.After` は変更後の全体、`diff` は変更点を示します。画面に表示する項目だけを変えるには、[比較後に表示を調整](display.ja.md)します。

## 必要なときだけ比較範囲を絞る

[実行例を展開したフォルダー](#手元の型に合う方法を選ぶ)で `dotnet run -- code --web` を実行すると、`web` のポートだけを比較できます。`attributes` と `reflection` にも `--web` を付けられます。実行例では `Report` の直前に次の処理を入れています。

```csharp
if (args.Contains("--web"))
{
    var nodes = schema.GetRepeat<Node>(nameof(App.Nodes));
    var port = nodes.Element.GetField<int>(nameof(Node.Port));
    schema = schema.Select(nodes.ByKey("web").Get(port));
}
```

`GetRepeat` と `GetField` は、選んだスキーマの項目を実行時に探します。先頭に別のノードが移っても、`ByKey("web")` は同じノードを追います。

属性から生成したスキーマだけを使う場合は、次のように短く書けます。エディターで項目を補完でき、`Port` の綴りやキーの型を間違えるとビルド時に分かります。

```csharp
var port = App.StructureFields.Nodes.ByKey("web").Port;
var selected = App.StructureSchema.Select(port);
```

`selected` を `Report` に渡しても、結果は同じです。生成された項目は、その項目を作ったスキーマで使います。別に作った定義に選択を移すときは、[保存した選択を復元](keys.ja.md#保存した選択を復元する)します。

```text
- Nodes — *Group*
  - web — *Group*
    - Port — 443

| Item | Before | After | Change |
| --- | --- | --- | --- |
| Nodes | *Group* | *Group* | Unchanged |
| Nodes / web | *Group* | *Group* | Unchanged |
| Nodes / web / Port | 80 | 443 | Modified |

- ノード — *グループ*
  - web — *グループ*
    - ポート — 443

| 項目 | 変更前 | 変更後 | 差分 |
| --- | --- | --- | --- |
| ノード | *グループ* | *グループ* | 変更なし |
| ノード / web | *グループ* | *グループ* | 変更なし |
| ノード / web / ポート | 80 | 443 | 変更 |

```

## 取得方法と訳語のキーをコードで指定する

`DefineApp` は子の定義を先に作り、`Group` と `Repeat` で親につなぎます。`x => x.Id` が照合キーです。`label` で訳語を取得し、`WithDisplayDefaults` に[翻訳の漏れを調べる](display-defaults.ja.md#不足の検査と表示時の補完)ためのキーを登録します。

```csharp
static StructureSchema<App> DefineApp()
{
    static StructureResourceKey Key(string name) => new(typeof(Labels), name);

    var timeout = Key("Limits_Timeout");
    var limits = StructureSchema.Define<Limits>("Limits", b =>
        b.WithDisplayDefaults(new(), timeout)
         .Scalar(nameof(Limits.Timeout), x => x.Timeout, label: timeout.GetString));

    var id = Key("Node_Id");
    var port = Key("Node_Port");
    var node = StructureSchema.Define<Node>("Node", b =>
    {
        b = b.WithDisplayDefaults(new(), id, port);
        b.Scalar(nameof(Node.Id), x => x.Id, label: id.GetString);
        b.Scalar(nameof(Node.Port), x => x.Port, label: port.GetString);
    });

    var group = Key("App_Limits");
    var name = Key("App_Name");
    var list = Key("App_Nodes");
    return StructureSchema.Define<App>("app", b =>
    {
        b = b.WithDisplayDefaults(new(), group, name, list);
        b.Group(nameof(App.Limits), x => x.Limits, limits, label: group.GetString);
        b.Scalar(nameof(App.Name), x => x.Name, label: name.GetString);
        b.Repeat(nameof(App.Nodes), x => x.Nodes, x => x.Id, node, label: list.GetString);
    });
}
```

同じ型を使っても、位置で照合すると並べ替えたときの結果が変わります。[キーと位置を比べる](https://immutive.github.io/StructuralView/ja/playground/?case=48&value=50)と、その違いを確かめられます。作成済みの定義に計算項目を足すには、[Extend で拡張](first-schema.ja.md#生成したスキーマを拡張する)します。
