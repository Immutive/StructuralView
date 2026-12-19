# C# で項目を選び、計算項目を追加する

[English](first-schema.md) ・ [ガイド一覧](README.ja.md)

単価 50 円、数量 2 の見積もりから、何を読みたいですか。どの項目を用意し、どう値を取り出すかを決めるのが**スキーマ**です。どの例も同じ見積もりを `Read` で読みます。

同じ項目を使い、定義の作り方だけを変えたい場合は、[属性・リフレクション・コードを比較](schema-sources.ja.md)できます。

[コンソールアプリ FirstView を作り、パッケージを追加](quick-start.ja.md#パッケージを追加する)します。次の例から**一つ**を選び、`FirstView/Program.cs` を丸ごと置き換えて `dotnet run --project FirstView` を実行してください。C# のトップレベルステートメントを使うので、型の宣言はファイルの末尾に置きます。

## 属性で宣言する

モデルを編集できる場合は、レコードに `[GenerateStructureSchema("quote")]` を付けます。コンパイル時に `Quote.StructureSchema` と `Quote.StructureFields` が生成されるので、単価を C# のプロパティで指定できます。

```csharp
using Immutive.StructuralView;

var price = Quote.StructureFields.UnitPrice;
var schema = Quote.StructureSchema.Select(price);

var quote = new Quote(50, 2);
var result = schema.Read(quote);
Console.WriteLine(result.Values.Single().Value);

[GenerateStructureSchema("quote")]
public sealed record Quote(int UnitPrice, int Quantity);
```

```text
50
```

選んだ項目は一つなので、`Single()` で単価の項目を取り出せます。全体を比較するなら、[項目を絞らずに比較する例](quick-start.ja.md#モデルを宣言して変更前後を比べる)を参照してください。明細の ID や表示名も[プロパティに付ける属性](keys.ja.md#明細の-id-を属性で宣言する)で指定できます。

## 実行時に項目を決める

利用者が画面で列を選ぶだけなら、`Quote` の完全な定義を残し、[選ぶたびに `Select` を呼びます](selection.ja.md#項目を画面で選ぶ)。単価と数量のうち、数量を定義自体に含めるか決める場合は `Define`、両方を残して小計を追加する場合は `Extend` を使います。

設定に応じて項目を増減する場合は、`Define` でスキーマを組み立てます。モデルに属性を付ける必要はありません。`Scalar` には項目 ID と、値を返す関数を渡します。ここでは `nameof` でプロパティ名を ID にしています。

```csharp
using Immutive.StructuralView;

var schema = StructureSchema.Define<Quote>("quote", b =>
{
    b.Scalar(nameof(Quote.UnitPrice), q => q.UnitPrice);
    if (!args.Contains("--price-only"))
        b.Scalar(nameof(Quote.Quantity), q => q.Quantity);
});

var quote = new Quote(50, 2);
foreach (var field in schema.Read(quote).Values)
    Console.WriteLine($"{field.Path[0].MemberId} = {field.Value}");

public sealed record Quote(int UnitPrice, int Quantity);
```

```text
Quantity = 2
UnitPrice = 50
```

この例では見積もり直下の項目の ID を `Path[0].MemberId` で取得します。`dotnet run --project FirstView -- --price-only` を実行すると数量の定義を省き、`UnitPrice = 50` だけが出力されます。既存の型から自動で項目を探す場合は、[Reflection を使う StructureSchema.From と型の規則](type-rules.ja.md)を参照してください。

## 生成したスキーマを拡張する

帳票だけに小計が必要なら、`Extend` で小計を加えたスキーマを作ります。元のレコードと生成したスキーマの項目は、単価と数量の二つのままです。

```csharp
using Immutive.StructuralView;

var schema = Quote.StructureSchema.Extend(b =>
    b.Scalar("Subtotal", q => q.UnitPrice * q.Quantity));

var quote = new Quote(50, 2);
foreach (var field in schema.Read(quote).Values)
    Console.WriteLine($"{field.Path[0].MemberId} = {field.Value}");

[GenerateStructureSchema("quote")]
public sealed record Quote(int UnitPrice, int Quantity);
```

```text
Quantity = 2
Subtotal = 100
UnitPrice = 50
```

`Subtotal` は新しい項目の ID です。計算用の型を使って項目を選ぶ方法は、[例 16](https://immutive.github.io/StructuralView/ja/playground/?case=16&value=50) と[明細の拡張](extensions.ja.md)で試せます。
