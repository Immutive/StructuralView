# スキーマを使って値のツリーを読み取る

[English](views.md) ・ [ガイド一覧](README.ja.md)

[最初の C# 例](first-schema.ja.md)では、同じレコードを使って、属性での宣言、実行時の定義、計算項目の追加を試せます。

同じ注文でも、配送担当者は送料を、経理担当者は明細ごとの金額を見ます。用途ごとに必要な項目を決めておけば、どの注文にも同じ読み方を使えます。

- **スキーマ** `StructureSchema<Order>` は、注文からどの項目をどう読み、どの値を同じとみなすかを決めた定義です。
- **値のツリー** `StructureTree` は、スキーマに一つの注文を渡して得る結果です。明細 7 の単価なら、この注文の 50 という値を必要になったときに読み取ります。

以下は[スキーマを組み合わせる実行例](../examples/ViewComposition/Program.cs)からの抜粋です。`before` と `after` は[注文モデルとサンプルデータ](../tests/OrderExample/Order.cs)の `OrderCase.Before()` と `OrderCase.After()` で作ります。[リポジトリから実行する手順](#手元で動かす)と[パッケージだけで始める手順](package-usage.ja.md)があります。

![注文の定義から明細7の単価を選び、変更後の注文なら50、変更前後を比べると100から50への変更を得る](order-view.ja.svg)

## 繰り返しの中をたどる

スキーマは、**単一値**（`Scalar`）、**グループ**（`Group`）、**繰り返し**（`Repeated`）で表す論理ツリーです。グループには名前付きの子があり、繰り返しには要素の定義が一つあります。要素の中にさらにグループや繰り返しを置けます。

たとえば[出荷ごとの梱包数量を比べる例](../tests/SelectionContracts/Program.cs) では、次の定義を使います。

```text
出荷指示
└─ Shipments   繰り返し（出荷 ID で照合）
   └─ 要素      グループ
      ├─ Id       単一値
      └─ Packing  グループ
         └─ Quantities  繰り返し（位置で照合）
            └─ 要素      単一値
```

1. 入力が届く前に、`GetFields()` と `GetFields(parent)` で定義をたどれます。出荷が 0 件でも 100 件でも、数量の定義は同じです。
2. `Dispatch.StructureFields.Shipments.ByKey(7).Packing.Quantities.ByIndex(1)` で出荷 7 の 2 番目の数量を選びます。`Read` はその出荷指示の値のツリーを返します。
3. `Compare` は出荷の並びが入れ替わっても同じ出荷の数量を照合します。例では 2 から 5 への変更が 1 件です。
4. `ForDisplay` では表示用のツリーから `GetSourcePath()` で元の位置に戻れます。行と列は[表を出力するとき](display.ja.md)に決めます。縦持ちと横持ちを切り替えても、比較結果と論理パスは共通です。

<a id="なぜ注文型に二つのプロパティがあるのか"></a>

## スキーマと生成された項目をどう使い分けるか

[注文の型](../tests/OrderExample/Order.cs) に `[GenerateStructureSchema("orders")]` を付けると、C# 14 の静的拡張プロパティが二つできます。使い分けの基準は「何をするか」と「どこを対象にするか」です。

| 書き方 | 役割 | 例 |
|---|---|---|
| `Order.StructureSchema` | 注文を読む、比較する、対象を絞る | `Order.StructureSchema.Compare(before, after)` で全体を比較 |
| `Order.StructureFields` | 生成時に分かる項目を、型と名前で指定する | `Order.StructureFields.Lines.ByKey(7).UnitPrice` で明細 7 の単価を指定 |

同じ注文型から、送料だけのスキーマや、税額を追加したスキーマも作れます。どれも型は `StructureSchema<Order>` です。`Order.StructureFields` で指定できるのは、このうち生成時に決まった項目です。

旧版の補助型を直接指定している場合は[移行手順](compatibility.ja.md#v020-から更新する)を確認してください。

[注文の例](selection.ja.md)で明細 7 をたどります。`Lines.UnitPrice` は明細共通の項目です。`Lines.ByKey(7).UnitPrice` で明細と項目を指定し、`Select` でその指定用のスキーマを作ります。変更後の注文を読むと 50 が得られます。

明細 7 の単価だけを比較してみます。

```csharp
var unitPrice = Order.StructureFields.Lines.ByKey(7).UnitPrice;
var schema = Order.StructureSchema.Select(unitPrice);
var comparison = schema.Compare(before, after);
```

1. `unitPrice` は明細 7 の単価を指します。まだ金額はありません。
2. `schema` は単価に絞った `StructureSchema<Order>` です。元のスキーマもそのまま使えます。項目の追加や規則の設定は `Select` の前に行います。
3. `comparison` では、`Before` と `After` から左右の値のツリーを、`Changes` から単価の変更を取得できます。片側の注文だけを読むなら `schema.Read(after)` を使います。

比較後に表示言語を変える場合は、同じ `comparison` に別の `StructureStyle` を渡します。左右の値を表示するために、再度 `Read` を呼ぶ必要はありません。

### 項目の一覧と、値の一覧

- 項目を選ぶ画面では、`schema.GetFields()` で最上位の定義、`schema.GetFields(parent)` でその直下の定義を取得します。実行時に追加した項目も、そのスキーマからたどれます。
- 特定の注文の内容を表示する画面では、`StructureTree tree = schema.Read(order);` として、`tree.Root.Children` から[値のツリー](tree.ja.md)をたどります。`tree.Values` なら値を順に処理できます。

`Order.StructureFields` は生成した定義を参照するためのショートカットです。このプロパティ自体は項目も値も保持しません。実行時に追加した項目は、そのとき受け取った項目や、拡張後のスキーマから指定します。

<a id="明細に税額を追加する"></a>

## 要素に計算項目を追加する

[実行例](../examples/ViewComposition/Program.cs) では、明細の小計の 10% を税額とします。明細 7 を位置で追うと、並べ替えの後に別の明細を読む可能性があります。ここでは `Line.Id` で照合します。

| 明細 7 | 変更前 | 変更後 | 差分 |
|---|---:|---:|---|
| 単価 | 100 | 50 | 変更 |
| 数量 | 1 | 2 | 今回は選択外 |
| 税額 | 10 | 10 | 変更なし |

### 生成と Reflection で同じ追加処理を使う

[実行例](../examples/ViewComposition/Program.cs)では、[注文](../tests/OrderExample/Order.cs)の明細に税額を追加します。どちらの方式でも `WithTax` にスキーマ、明細の一覧、単価の項目を渡します。定義の作り方だけを変える場合は、[同じ帳票を 3 方式で作る例](schema-sources.ja.md)で試せます。

```csharp
var generated = Order.StructureSchema;
var items = Order.StructureFields.Lines;
var generatedSelection = WithTax(generated, items.Source, items.UnitPrice);
var reflected = StructureSchema.From<Order>("orders");
var lines = reflected.GetRepeat<Line>(nameof(Order.Lines));
var reflectedSelection = WithTax(reflected, lines, lines.Element.GetField<decimal>(nameof(Line.UnitPrice)));
```

両方とも `StructureSchema<Order>` です。`items.Source` は生成したプロパティから、共通の API で使える明細一覧の定義を取り出します。生成した項目は生成したスキーマに、Reflection から得た項目はそのスキーマに渡します。別々に作ったスキーマの間で選択を渡すには、同じ ID と互換性のある定義を用意し、[保存と復元](display.ja.md#選んだ項目を次回も使う)で検証します。

**開発版では**コールバックから項目を返し、`out var tax` で受け取れます。複数の項目を受け取る場合はタプルを返します。ルートに追加するときや、[手書きでスキーマを定義するとき](../site/Scenarios/Case02.cs)も同じ方法を使えます。`Define` ではラムダの引数を `(StructureBuilder<Stock> b)` のように指定すると、`out var lots` の型を推論できます。スキーマだけ必要なら `out` を省きます。

```csharp
static StructureSchema<Order> WithTax(StructureSchema<Order> source, StructureRepeat<Order, Line> lines,
    StructureField<Line, decimal> unitPrice)
{
    var row = lines.ByKey(7);
    var price = row.Get(unitPrice);
    var extended = source.Extend(lines, "tax", b =>
        b.Scalar("Tax", line => line.Subtotal * 0.10m), out var tax);

    if (source.GetDescendants().Any(field => field.MemberId == "Tax") ||
        !extended.GetDescendants().Any(field => field.MemberId == "Tax"))
        throw new InvalidOperationException("拡張したスキーマだけに税額が必要です。");
    return extended.Select(price, row.Get(tax));
}
```

`Extend` の定義処理はその場で実行され、税額を指す `tax` を受け取れます。計算式は必要な明細の税額を読むまで実行されません。元のスキーマでも使う単価と、追加した税額を一度に選べます。

<a id="小計を除いた見積書を作る"></a>

### 計算項目を除いた定義を作る

同じ注文を見積書にも使います。見積書では、明細に小計を載せず、単価の 10% を 1 個あたりの税額とします。[実行例](../examples/ViewComposition/Program.cs)の `items` は `Order.StructureFields.Lines`、`before` と `after` は変更前と変更後の注文です。

```csharp
var quote = Order.StructureSchema.Transform(items, line => line
    .Without(items.Subtotal)
    .Extend(b => b.Scalar("Tax", x => x.UnitPrice / 10)));
var quoteLines = quote.GetRepeat(items.Source);
var tax = quoteLines.Element.GetField<decimal>("Tax");
var tax8 = quote.Select(quoteLines.ByKey(8).Get(tax));
var saved = tax8.SaveSelection();
var revised = quote.RestoreSelection(saved).Compare(before, after);
var difference = revised.Changes.Single();
```

明細 8 の単価が 25 から 40 になり、1 個あたりの税額が 2.5 から 4 に変わります。明細 7 の税額は計算しません。

| 目的 | 操作 | 見積書での結果 |
|---|---|---|
| 定義自体を変える | `Transform` で明細の定義を受け取り、`Without` と `Extend` を適用 | 元の注文には小計が残り、見積書だけに税額がある |
| 読み取る範囲を決める | 合成が終わってから `Select` | 明細 8 の税額だけを取得・比較する。定義には他の項目も残る |
| 表示だけを変える | [表示設定](display.ja.md)の `Hidden` | 元の値や差分は残る。機密情報を取得対象から外すには使えない |

`GetRepeat(items.Source)` は変換後の一覧を取得します。Reflection なら `quote.GetRepeat<Line>("Lines")` で取得できます。既存のグループを探すときは `GetGroup<TGroup>`、単一値を探すときは `GetField<TValue>` を使います。登録する側はビルダーの `Group`、`Repeat`、`Scalar` です。

`Transform` は直下のグループ、オブジェクトの一覧、値がオブジェクトの辞書を対象に、指定した配置の定義だけを変えます。渡された定義から新しい定義を作って返します。変換関数は定義を作るときに一度だけ実行されます。

例えば、[同じ商品型を一覧と辞書で使う場合](../tests/StructuralView.ViewKeys/CollectionKeys.cs)、辞書の値から単価を外しても一覧には単価が残ります。商品番号に `StructureSchemaKey` 属性があっても、辞書は引き続き辞書自身のキーで照合します。

- `Without` で除外できるのは直下の単一値です。キーを値の一覧から除外しても、照合や経路で引き続きキーを使います。除外した ID は派生先の同じ階層には再登録できません。小計を選んで保存した設定は、見積書への復元時に拒否されます。
- `Without` と `Transform` は、独立した追加 ID を渡す `Extend` や `MapSource` より先に使います。例のように追加 ID を渡さない `Extend` なら、追加後も変換できます。再帰する Reflection 定義の変換や、自己参照の枝自体の置き換えには対応していません。

### 属性が一つもないモデルを使う

[実行例](../examples/ViewComposition/Program.cs)では、変更前の `plainBefore` に明細 7、8 の順で値が入り、変更後の `plainAfter` では明細 8 が先頭に移ります。明細 7 を ID で追うと、単価が 100 円から 50 円に下がったと分かります。

```csharp
sealed record PlainOrder(IReadOnlyList<PlainLine> Lines);
sealed record PlainLine(int Id, decimal UnitPrice, int Quantity);
```

`StructureSchema.From<PlainOrder>("positional-orders")` は公開メンバーを読み取ります。この例では `Id` という名前だけからキーを推測しないので、並べ替えると `ByIndex(0)` が指す明細は 7 から 8 に変わります。

並べ替えの前後で同じ明細 7 の単価を調べるには、`WithKey` で明細の照合方法だけを変えます。元のスキーマでは引き続き位置で指定できます。

```csharp
var positional = StructureSchema.From<PlainOrder>("positional-orders");
var rows = positional.GetRepeat<PlainLine>(nameof(PlainOrder.Lines));
var id = rows.Element.GetField<int>(nameof(PlainLine.Id));
var keyed = positional.WithKey(rows, id, policyId: "order-line-id");
var line7 = keyed.GetRepeat(rows).ByKey(7);
var unit = keyed.Select(line7.Get(rows.Element.GetField<decimal>(nameof(PlainLine.UnitPrice))));
```

`unit.Compare(plainBefore, plainAfter)` は単価 100 から 50 への変更を返します。[照合キーと設定の保存](keys.ja.md)では、生成したスキーマでの指定と、規則を変更したときの扱いを説明します。

注文に含める項目を自分で定義するなら、`Define` と `Repeat` を使えます。次の例では、税額を追加した別のスキーマで明細を読みます。

```csharp
var reflectedLine = StructureSchema.From<PlainLine>("line").Extend(b => b.Scalar("Tax", Tax));
var plainComparison = SelectById(reflectedLine).Compare(plainBefore, plainAfter);
```

```csharp
static decimal Tax(PlainLine line) => line.UnitPrice * line.Quantity * 0.10m;

static StructureSchema<PlainOrder> SelectById(StructureSchema<PlainLine> item)
{
    var schema = StructureSchema.Define<PlainOrder>("plain-orders", b =>
        b.Repeat(nameof(PlainOrder.Lines), order => order.Lines, line => line.Id, item));
    var row = schema.GetRepeat<PlainLine>(nameof(PlainOrder.Lines)).ByKey(7);
    return schema.Select(row.Get(item.GetField<decimal>(nameof(PlainLine.UnitPrice))),
        row.Get(item.GetField<decimal>("Tax")));
}
```

`Define` で作った親に含まれるのは登録した項目です。親に送料も必要なら、その項目も登録します。既存の親にある送料をそのまま残したいときは、`WithKey` で一覧だけを指定します。`WithComparer` は単一値の等価性を設定します。

### 設定を保存して別のバージョンで使う

`SaveSelection` は選んだ項目と、その項目へたどる途中の各一覧の照合方法を保存します。明細の選択を復元するときは、`RestoreSelection` が現在の定義と照合します。定義全体の違いは `ExportStructure` の結果を比較して確認できます。どちらもアプリが指定した `policyId` を使います。[未指定の場合や古い設定の扱い](keys.ja.md#保存した選択を復元する)も確認してください。

### 表示名と書式も実行時に決める

[実行例](../examples/ViewComposition/Program.cs)の `plainComparison` は、[属性のないモデル](#属性が一つもないモデルを使う)で 2 つの注文を比較した結果です。変更後の単価は日英ともに `50.00` と表示し、項目名を「単価」と「Unit price」に切り替えます。

```csharp
var price = new StructureItemStyle
{
    Label = culture => culture.TwoLetterISOLanguageName == "ja" ? "単価" : "Unit price"
}.WithFormat<decimal>((value, culture) => value.ToString("N2", culture));
var style = new StructureStyle { Culture = CultureInfo.GetCultureInfo("en-US") }
    .WithMember<PlainLine>(nameof(PlainLine.UnitPrice), price);
var japanese = plainComparison.RenderMarkdown(style with { UICulture = CultureInfo.GetCultureInfo("ja-JP") });
var english = plainComparison.RenderMarkdown(style with { UICulture = CultureInfo.GetCultureInfo("en-US") });
```

この指定は表示にだけ使います。キーも比較結果も同じです。モデルを編集できる場合は、[標準の Display と DisplayFormat 属性](display.ja.md) で既定の表示を指定できます。

<a id="単価を一度だけ取得して金額と税額に使う"></a>

## 一度読み取った値を複数の計算で使う

比較前に、価格表の版と商品 ID から価格を引ける不変の表を用意します。過去の結果を再現するには注文と一緒に版を残し、その版の価格表を参照できるようにします。遅延計算が実行されるのは、数時間後に詳細を開いたときかもしれません。その時点の DB や時計を参照すると結果が変わり得ます。[価格参照の測定範囲](../benchmarks/price-sharing.ja.md)

単価を価格表から取得するとします。単価、金額、税額の三つの `Scalar` がそれぞれ価格表を引くと、全項目を読むときに同じ単価を 3 回取得します。

[アプリ側の明細型 `PricedLine`](../examples/ViewComposition/PricedLine.cs) は、単価を `Lazy<decimal>` に保持します。`Scalar` で定義した金額と、`Extend` で追加した税額が同じ単価を使います。`MapSource` で、元の明細を読むたびに新しい `PricedLine` を作ります。

```csharp
var amounts = PricedLine.Define();
var prices = amounts.MapSource<Line>(line => new PricedLine(line, Lookup));
var quantity = prices.GetField<int>("Quantity");
```

[実行例](../examples/ViewComposition/Program.cs) の `Lookup` は価格表を引く代わりに、呼び出し回数を数えて明細の単価を返します。`prices.Select(quantity)` で数量だけを読むと、呼び出しは 0 回です。数量 2 の明細を `prices.Read(input)` で読み、同じ結果を表示したときの出力です。

```text
単価 100、金額 200、税額 20.00、価格表の参照 1 回
```

別の `Read` では改めて単価を取得します。[一覧を比較する例](../tests/SelectionContracts/Program.cs) では、親の `Repeat` で明細を `PricedLine` に変換し、子の定義に `amounts` を使います。`ByKey(7)` で明細 7 を選ぶと、価格表を引くのは比較前後の明細 7 で各 1 回です。この例では全明細の `PricedLine` を作るので、件数が多い場合はその費用も考慮してください。

計算方法や丸め規則はアプリで決めます。規則の変更を検出したい場合は `calculationId` に版を含め、変更時に更新して、保存した定義と現在の定義を比較します。`RestoreSelection` はアプリが用意したスキーマ上で選択を復元します。計算処理そのものは保存されません。

## 手元で動かす

[必要な SDK とランタイム](verification.ja.md#通常の検証)を用意し、リポジトリのルートから実行します。明細 7 では単価が 100 から 50 に変わり、税額は 10 のままです。

```sh
dotnet run --project examples/ViewComposition -c Release -f net10.0
```

> 生成したプロパティを別の名前空間から呼ぶときは、モデルの名前空間を `using` で読み込みます。型名や既存のメンバー名が `StructureFields` または `StructureSchema` と重なると、二つの入口が生成クラスに移ります。例えば `Order` に同名のメンバーがある場合は `OrderStructure.Schema` と `OrderStructure.StructureFields` を使います。Reflection を使う例には、実行時の型情報と動的コード生成が必要です。

呼び出し側に項目が見つからないときは[プロジェクトの参照と公開範囲](../skills/structuralview/SKILL.ja.md)を確認してください。
