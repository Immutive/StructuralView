# どの項目を比較するか

[English](selection.md) ・ [ガイド一覧](README.ja.md)

[属性から生成したスキーマ](quick-start.ja.md)は、そのままで全項目を読み取ったり比較したりできます。特定の用途で扱う項目を絞るときに `Select` を使います。

注文の変更を確認します。送料と明細 7 の単価・小計だけを確認する例で、定義から実際の値までをたどります。

以下は[注文の実行例](../examples/OrderReview/Program.cs)からの抜粋です。`before` と `after` は[注文モデルとサンプルデータ](../tests/OrderExample/Order.cs)の `OrderCase.Before()` と `OrderCase.After()` で作ります。[必要な SDK とランタイム](verification.ja.md#通常の検証)を用意し、リポジトリのルートから実行すると、変更した単価と送料が表示されます。

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0
```

<a id="注文のツリーから選ぶ"></a>

## スキーマのツリーから項目を選ぶ

[注文の型](../tests/OrderExample/Order.cs) にあるのは、配送の設定と明細の一覧です。次の図は注文を一つも読み取らずに分かる構造です。

```text
注文 Order
├─ 配送 Shipping
│  └─ 送料 Cost
└─ 明細 Lines  （Id で照合する繰り返し）
   └─ 要素 Line  （グループ）
      ├─ Id
      ├─ 単価 UnitPrice
      ├─ 数量 Quantity
      └─ 小計 Subtotal  （単価 × 数量）
```

`Order.StructureSchema` には、このツリーの読み方と比較方法が定義されています。`Order.StructureFields` はツリーの項目を名前で指定するための入口です。たとえば `Order.StructureFields.Lines.UnitPrice` は、[条件を指定する](display.ja.md#表示文字列で明細を探す)ときに使う明細共通の単価です。読み取るときは `Order.StructureFields.Lines.ByKey(7).UnitPrice` のように、対象の明細も指定します。

```csharp
var schema = Order.StructureSchema;
var fields = Order.StructureFields;
// Follow line 7 by ID even if it moves to a different position.
// 明細が移動しても ID 7 の単価と小計を追跡する。
var line = fields.Lines.ByKey(7);
var selected = schema.Select(fields.Shipping.Cost, line.UnitPrice, line.Subtotal);
```

`Select` は項目と範囲の組み合わせを検査し、選んだ範囲を読む `StructureSchema<Order>` を返します。ここまで注文の値は読みません。注文を渡すと、明細の照合に必要な各明細のキーを調べます。明細 8 の単価は読みません。

| 調べる範囲 | 明細の指定 | 明細の順番が変わったとき |
|---|---|---|
| 明細 7 | `ByKey(7)` | 同じキーの明細を追う |
| 全明細 | `All()` | 一覧の照合規則に従う |
| 先頭の要素 | `ByIndex(0)` | 位置で照合する一覧の先頭を読む。キー付きの注文例では使えない |
| 条件に合う明細 | [元の値や表示文字列で絞り込む](display.ja.md#表示文字列で明細を探す) | 比較では片側でも合えば両側を調べる |

> 明細に `Source` や `Where` など一覧の操作と同名の項目がある場合も、範囲を指定した後なら `lines.ByKey(7).Source` のように選べます。条件に使う項目の定義は、たとえば文字列なら `lines.Source.Element.GetField<string>("Source")` で取得できます。

<a id="明細の商品のコードで絞る"></a>

## 子の項目に条件を付ける

[同じ型の一覧を二つ持つ注文の実行例](filters.ja.md)では、`lines.Where(lines.Product.Code, code => code == "A").Price` で今回の商品 A の単価を選びます。誤って前回の一覧の項目を条件にするとコンパイルできません。共通の項目定義を別の一覧にも使う場合は、その一覧の `Source` を明示します。

## 項目を画面で選ぶ

データの到着前に列を選べるように、**全項目を持つスキーマ**から候補を作ります。次の `Program.cs` は[コンソールアプリ](quick-start.ja.md)で単独で動きます。一覧は一つです。利用者が商品 7 の単価を選び、その設定をタプルでメモリに保存したとします。その後に比較するデータを用意します。

```csharp
using Immutive.StructuralView;
using System.Globalization;

var schema = Catalog.StructureSchema;
var items = schema.GetFields().Single();
var element = schema.GetFields(items).Single();
var menu = schema.GetFields(element).Where(f => f.Kind == StructureFieldKind.Scalar).ToArray();
foreach (var field in menu)
    Console.WriteLine(field.GetDisplayName(CultureInfo.GetCultureInfo("ja-JP")));

var choice = menu.Single(f => f.MemberId == "price");
var saved = (choice.SchemaId, choice.Id, Key: 7);

if (!schema.TryGetField(saved.SchemaId, saved.Id, out var column))
    throw new InvalidOperationException("Choose a column again.");
var request = schema.GetSelection(column, StructureElementSelector.ByKey(items, saved.Key));
var selected = schema.Select(request);
var before = new Catalog([new(7, 50), new(8, 60)]);
var after = new Catalog([new(8, 60), new(7, 75)]);
var diff = selected.Compare(before, after);
foreach (var value in diff.After.Values)
    Console.WriteLine($"{value.SelectionIndex} -> {value.Value}");
Console.WriteLine(diff.Changes.Count());

[GenerateStructureSchema("catalog")]
public record Catalog(Item[] Items);
public record Item(
    [property: StructureSchemaKey] int Id,
    [property: StructureSchemaMemberId("price"), StructureDisplayName("単価")] int Price);
```

```text
Id
単価
0 -> 75
1
```

`Price` は C# の名前、`price` はメンバー ID、`単価` はこの例で固定した表示名です。保存するのは定義の `(SchemaId, Id)` と要素のキー `7` です。最初の指定（`SelectionIndex` は 0）で、移動後も商品 7 の単価 75 を取得できました。変更は 50 → 75 の 1 件です。`Path` はこの入力での値の位置を示します。表示文字列は言語によって変わり得ます。

**開発版では**スキーマ ID と項目 ID を `StructureFieldReference` でまとめて扱えます。上の例では `var saved = (choice.Reference, Key: 7);` として、`schema.TryGetField(saved.Reference, out var column)` で列を取得できます。参照が識別するのは列です。行のキーは別に保持するか、行と列を含む選択全体を `SaveSelection()` で保存します。

`"price"` を `"Id"` に替えて試してください。同じ商品の ID は 7 のままなので変更は 0 件です。現在値だけなら `selected.Read(after)` を使います。[設定を永続化する](selection-parts.ja.md)場合は、一覧の識別子と照合規則も保存し、定義を照合してから選択を戻してください。

**注文への応用**　以降は[注文のスキーマ](#スキーマのツリーから項目を選ぶ)に戻ります。

比較する列を利用者が決める場合は、`schema.GetFields()` と `schema.GetFields(parent)` で選択肢を表示できます。項目を保存するときは `StructureFieldInfo.SchemaId` と `Id` を組にします。後から追加した項目は注文全体とスキーマ ID が異なることがあります。`schema.TryGetField(schemaId, fieldId, out var field)` が false なら、現在の定義から選び直します。

利用者が選び直せるように、`Select` を呼ぶ前の完全なスキーマを保持します。`IsSelected` が `true` のスキーマで `GetSelection` を呼ぶと `InvalidOperationException` になります。

開発版では `schema.Select(field).Select(other)` のように続けて呼ぶと `SVGEN006` が警告します。両方を選ぶには `schema.Select(field, other)` と指定します。選択後は `Read` や `Compare` を使い、`Extend`、`BeginEdit`、`Validate` は完全なスキーマから始めます。診断の対象は直接連続する呼び出しです。変数を経由したときも実行時に検査します。

`GetSelection` の対象は `Kind` が `Scalar` の項目です。[保存した ID で単価を探す実行例](../tests/SelectionContracts/StoredColumns.cs)のように、明細の繰り返しの定義を `lines`、その中の単価の定義を `price` とすると、明細 7 の単価を選ぶ指定は `schema.GetSelection(price, StructureElementSelector.ByKey(lines, 7))` です。戻り値を型付きの指定と一緒に `schema.Select(...)` に渡せます。`ByKey` には `lines.KeyType` に合う値を渡します。整数のキーを文字列から自動変換する処理はありません。

`schema.GetAncestors(field)` は直上の親から最上位の項目までを順に返します。繰り返しが複数あるときは、この順を逆にして `Kind` が `Repeated` の項目に一つずつ、外側から条件を指定します。[出荷と梱包数量の例](../tests/SelectionContracts/Program.cs)の `CheckLogicalTree` では、出荷 ID 7 と数量の添字 1 をこの順で指定します。繰り返しがない送料なら `schema.GetSelection(cost)` だけで選べます。

| 選ぶ範囲 | `StructureElementSelector` の指定 |
|---|---|
| 全明細 | `All(lines)` |
| 条件に合う明細 | `Where<decimal>(lines, price, value => value >= 100m)` または `WhereDisplayValue(lines, price, style, test)` |
| 位置で照合する一覧の先頭 | `ByIndex(items, 0)` |
| 多次元配列の一つの要素 | `ByCoordinate(cells, 2, 4)` |

辞書のキーや配列の座標そのものを取得するときは、繰り返し直下の `IsMapKey` が true の定義を使います。指定した座標のセルの値を取得するときは、値の定義を選び、`ByCoordinate` で位置を絞ります。[セルを選択するテスト](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs)

`GetSelection` で組み立てた指定について、`Select` は入力を読む前に項目の経路と条件の順序を検証します。キーや条件の型が違うと、指定を作る時点で `ArgumentException` になることもあります。`Where` と `WhereDisplayValue` を含む指定は関数を使うため保存できません。

## 結果を取り出す

| 必要な結果 | 呼び出し方 |
|---|---|
| 現在値や再利用するツリー | `Read(input)` |
| 変更の有無 | `Compare(before, after).HasChanges` |
| 通知を受けながら集計 | 値なら `VisitValues`、変更なら `VisitChanges` |
| 後から開く詳細 | `Compare` の結果を保持し、`Changes`、`Before`、`After` を読む |
| 同じスキーマインスタンスで読んだ二つのツリーの比較 | `CompareTrees` |

左右が同じ不変オブジェクトなら、比較時に値の取得をすべて省く場合があります。変更が 0 件でも、取得関数が正常に動くかは未確認です。[評価と再利用](design.ja.md)を参照してください。

[項目を選ぶ例](#スキーマのツリーから項目を選ぶ)の `selected` には、送料と明細 7 の単価・小計が含まれます。`after` は変更後の注文です。明細 7 の単価は 50 円です。

一つの注文には `Read`、二つの注文には `Compare` を使います。どちらも同じ型のツリーから値を取得できます。

```csharp
StructureTree tree = selected.Read(after);
```

| 目的 | 呼び出し | この例の結果 |
|---|---|---|
| 注文を一つだけ読む | `tree.Values` | 選択順に 1500.5、50、100 |
| 選んだ項目のツリーを開く | `tree.Root` | 配送と明細の下に選択した値 |
| 変更を確認する | `var comparison = selected.Compare(before, after);` | `comparison.Changes` に単価と送料の 2 件 |
| 比較に使った変更後の注文を表示する | `comparison.After.Values` | 変更後の値を取得し直さずに使える |

`Read` と `Compare` は呼ぶたびに新しい評価を始めます。一つの結果からは、値の一覧、ツリー、[複数の言語での表示](display.ja.md) を繰り返し使えます。

指定したキーの明細がなければ `Missing`、途中の親が null なら `NullAncestor` です。項目そのものが null の場合は `Present` で、値が null です。空の一覧を `All()` で読むと値は 0 件です。

<a id="単価の再取得を避ける"></a>

## 同じ値の再取得を避ける

変更前後の注文がそろっていれば、最初に `var comparison = selected.Compare(before, after);` として、その結果を画面で共有します。[取得回数を確認する例](../tests/ChangeReuse/TreeReuse.cs) では、明細が 1 件の注文を次の順に開きます。条件を付けずに明細を比較したときの累計です。

| 画面で開くもの | 変更前の単価の取得回数 | 変更後の単価の取得回数 |
|---|---:|---:|
| 比較を準備 | 0 | 0 |
| `comparison.Before.Values` を列挙 | 1 | 0 |
| `comparison.Changes` を列挙 | 1 | 1 |
| `comparison.After.Values` を列挙 | 1 | 1 |

<a id="先に読んだ注文と比較する"></a>

## 先に読み取った結果と比較する

最初の注文を画面に出した後で改訂版が届く場合は、最初の `Read` の結果を取っておきます。[注文の実行例](../examples/OrderReview/Program.cs) では、単価が 100 以上の明細を調べます。明細 7 の単価は 100 から 50 に下がります。`lines` は `fields.Lines` です。

```csharp
var byValue = lines.Where(lines.UnitPrice, amount => amount >= 100m);
var prices = schema.Select(byValue.UnitPrice);
var original = prices.Read(before);
var path = original.Values.Single().Path;

var revised = prices.Read(after);
var result = prices.CompareTrees(original, revised);
bool found = result.After.TryGetNode(path, out var unitPrice);
```

| 同じ位置を調べる操作 | 結果 |
|---|---|
| `original.TryGetNode(path, out var oldPrice)` | `true`。単価 100 |
| `revised.TryGetNode(path, out _)` | `false`。変更後だけでは条件外 |
| `result.After.TryGetNode(path, out var unitPrice)` | `true`。変更前が条件に合うので、変更後の単価 50 も比較対象 |
| `result.Changes.Single().Kind` | `Modified`。明細は残っている |

二つとも **同じ `prices` インスタンスの `Read`** で取得します。`Select` や `RestoreSelection` をやり直した結果や、比較結果の `Before`・`After` を渡すと `ArgumentException` になります。比較相手を変えるときも `original` を使えます。未取得の値は必要なときに読みます。結果を使い終えるまで入力を変更しないでください。

[同じ不変の入力を比較する例](../tests/ChangeReuse/SnapshotSharing.cs)では、`prices.Compare(before, before)` と `prices.CompareTrees(original, original)` のどちらも、差分を調べるだけなら値の取得と条件判定を省きます。取得エラーも確認したいときは `Values` を列挙して対象の値を読みます。同じ `before` から二つの `Read` を作った場合は、それぞれの評価を使います。

### 入力の型や単位が異なるとき

[取り込みデータと見積りの比較例](../tests/ChangeReuse/CommonOrder.cs) では、整数の 1250 セントを同じ通貨の 12.50 に換算し、商品コードを大文字・小文字の区別なく照合します。両方を共通の明細型に変換し、同じ定義の `Read` に渡します。換算と照合規則はアプリが選びます。

| 取り込みデータ | 見積り | 結果 |
|---|---|---|
| A、1250 セント | a、12.50 | 一致 |
| B、400 セント | b、4.75 | 単価が 4.00 から 4.75 に変更 |
| C、600 セント | d、6.00 | C を削除し d を追加。元の添字は両方とも 2 |

## 変更や表示行から項目の定義を調べる

`Select` または `RestoreSelection` で選んだ結果では、`schema.TryGetField(change, out var field)` で変更に対応する定義を取得できます。並べ替えの場合は繰り返しの定義です。`ForDisplay` の表示ノード（`StructureDisplayNode`）には `schema.TryGetField(row, out var field)` を使います。[同名の列を区別する例](../tests/SelectionContracts/StoredColumns.cs) では、単価と数量が同じ表示名でも元の定義を識別できます。

選択に使ったスキーマで取得してください。別に作成したスキーマの結果、項目を選択せずに比較した結果、表示用のルートや合成した見出しでは false を返します。どの明細の単価かも調べるときは、変更の `Path` や表示行の `GetSourcePath()` でキーを確認します。

## 既知の位置から値を探す

明細番号が最初から分かる場合は `ByKey` で選びます。表示中の項目から元の値に戻るときは `GetSourcePath()` で論理位置を得て、`TryGetNode` に渡せます。`StructurePath.Root` はルートを指します。位置を探す途中で必要なキーや選択条件は評価されます。

値が null でもノードが存在すれば `true`、その位置が選択外か存在しなければ `false` です。`Missing` の `Path` は最後に到達した親を指すことがあります。指定した値を取得できたかは `Status` で確認し、同じ位置の欠損は [元の指定の番号](keys.ja.md#取得件数が変わる指定を画面の行に戻す) で区別します。別の定義とパスが一致しても、取得関数が同じ意味を持つとは限りません。

取得関数が例外を送出した場合も、同じ結果でその項目をたどると失敗が再現します。入力を修正して再試行するときは、新しい評価を始めます。

## 変更を一度だけ処理する

[選んだ項目と変更前後の注文](#スキーマのツリーから項目を選ぶ)を使います。単価と送料が変わり、小計は 100 円のままなので、次の処理には 2 件の変更が届きます。

変更の有無を知るだけなら `comparison.HasChanges` で最初の変更まで調べます。多数の変更を集計する場合は、個々の変更を受け取り、その場で数えることもできます。

```csharp
var counter = new ChangeCounter();
selected.VisitChanges(before, after, ref counter);
```

```csharp
internal struct ChangeCounter : IStructureChangeVisitor
{
    public int Count { get; private set; }

    public bool Modified<TValue>(in StructureVisitPath path, TValue before, TValue after)
    {
        Count++;
        return true;
    }

    public bool Structural(StructureChange change)
    {
        Count++;
        return true;
    }
}
```

`Modified` は値の変更、`Structural` は追加・削除や並べ替えなどを受け取ります。続けるときは true、途中で止めるときは false を返します。この例では `counter.Count` は 2 です。

[注文例の全コード](../examples/OrderReview/Program.cs)　｜　[明細 512 件で件数の取得と詳細の再利用を比較](../benchmarks/README.ja.md)
