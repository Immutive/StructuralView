# 比較結果の表示と検索

[English](display.md) ・ [ガイド一覧](README.ja.md)

画面に出さない変更も履歴に残すなら、比較してから表示を絞ります。値を取得する必要もない場合は、比較の前に対象から外します。

<a id="送料を比較から外すか表示だけで隠すか"></a>

## 比較から外すか、表示だけで隠すか

例えば、値引きの承認担当は明細の単価を確認し、別の担当者が決める送料は審査しません。監査担当は同じ注文の改訂について、単価と送料の両方を追います。[注文の例](overview.ja.md#比較する項目を決める)では、明細 7 の単価が下がり、送料が上がりました。画面に単価だけを出す二つの方法を比べます。

| 目的 | 操作 | 変更件数 | 送料の取得 |
|---|---|---|---|
| 単価の変更だけを調べる | `Select` | 1 | 取得しない |
| 監査対象を保ち、承認画面には単価だけを出す | `ForDisplay` | 2 | 左右で各 1 回 |

[Playground で二つの結果を比べる](https://immutive.github.io/StructuralView/ja/playground/?case=49&value=50)

**共有前に閲覧権限を確認してください。** 非表示は見せ方の設定です。比較結果には送料が残り、元の経路から実際のキーも分かります。アプリで権限を確認し、表示名やキーを含めて渡す内容を点検します。

送料の取得を避けるには `schema.Select(line.UnitPrice)` で単価に絞ります。変更を記録したいときは両方を比較し、`WithMember` で配送グループを、または `HiddenPaths` で送料だけを隠します。隠した金額は元のツリーから参照できます。

[出力時の配置](rendering.ja.md) ・ [表示順と書式の変更](display-defaults.ja.md)

<details>
<summary>実行例から Markdown と HTML を書き出す</summary>

リポジトリのルートで[注文の実行例](../examples/OrderReview/Program.cs)を起動します。以下のコードも同じ入力を使います。

```sh
dotnet run --project examples/OrderReview -c Release -f net10.0 -- artifacts/example
```

</details>

## 自作の画面に表示する

[比較する 3 項目](selection.ja.md#スキーマのツリーから項目を選ぶ)を選びます。[Program.cs](../examples/OrderReview/Program.cs) で `tree = selected.Read(after)` は現在の注文、`comparison = selected.Compare(before, after)` は変更前後の比較です。`japanese` は表示言語と書式を `ja-JP`、経路の区切りを `・` に設定します。

| 選んだ項目 | 変更前 → 変更後 | 配送を隠した画面 |
|---|---|---|
| 送料 | 1200 → 1500.5 | 変更あり。非表示 |
| 明細 7 の単価 | 100 → 50 | 変更あり。表示 |
| 明細 7 の小計 | 100 → 100 | 変更なし。比較画面の既定では省略 |

変更後に表示される値が 1 件に決まるため、ここでは `Single()` を使えます。一般の画面では 0 件や複数件にも対応できるよう、`foreach (var value in screen.After.Values)` で列挙してください。

購入者に表示する変更後の単価から、`GetCounterpart` で変更前の単価を探せます。

```csharp
StructureDisplayTree current = tree.ForDisplay(japanese);
var customer = japanese.WithMember<Order>(nameof(Order.Shipping), new() { Hidden = true });
var screen = comparison.ForDisplay(customer);
var price = screen.After.Values.Single();
var previous = screen.GetCounterpart(price);
Console.WriteLine($"{price.DisplayPath}  {previous?.Text} → {price.Text}  {price.Status}");
```

```text
明細・7・単価  100 → 50  変更
```

- **親子をたどる**　`current.Root` から `Children` をたどり、`Name` と `Text` を使います。ルートを隠すと `Root` は null です。子だけをすべて隠したときはルートが残ります。表示用の文字列はプレーンテキストです。HTML に埋め込む際はエスケープしてください。
- **値を並べる**　`current.Values` は表示順に単一値のノードを返します。空文字と null は `IsEmptyString` と `IsNull` で区別できます。小数の単価を別システムに渡す場合は、丸める前の値を `tree.Values` から取得します。
- **左右を対応付ける**　`screen.Before` と `screen.After` はそれぞれ `StructureDisplayTree` です。明細を並べ替えても、`GetCounterpart` は比較時の対応に従います。相手が表示されていないときは null を返します。追加と削除は該当する側で子までたどれます。
- **変更を数える**　この例の `ChangeCount` は 2、`HiddenChangeCount` は 1 です。追加した明細の一部を隠すと、明細の追加 1 件を `PartiallyVisibleChangeCount` に数えます。平坦化で変更箇所のノードがなくなり、変更全体が表示されている場合は `UnrepresentedChangeCount` に数えます。

たとえば明細 7 と 8 の順序を入れ替えてから明細 8 を隠すと、左右とも明細 7 だけが見えます。この場合、並べ替えは `HiddenChangeCount` に 1 件として含まれます。明細一覧のノードには元の比較結果を示す `StructureChangeKind.Reordered` が残ります。

`ForDisplay` は表示対象をまとめて書式化します。同じ画面を描き直すときは結果を使い回せます。比較では既定で差分に関連する項目に絞ります。全項目を表示する場合は `DifferencesOnly = false` にします。表の配置を指定する `Layout` はツリーの形に影響しません。

### 変更を一件ずつ調べる

[自作の画面に表示する](#自作の画面に表示する)で作った `screen` は、比較結果 `comparison` から送料を隠した表示です。単価と送料が変わったので、`screen.Changes` には 2 件残っています。次のループは非表示の変更を飛ばすため、単価だけを出力します。[例 49 で件数を確認する](https://immutive.github.io/StructuralView/ja/playground/?case=49&value=50)
`screen.Changes` には、非表示の変更も含めて、比較した順に変更が入ります。`Change` は元の `comparison.Changes` にある変更そのものです。`Before` と `After` から、その変更箇所を直接表す表示項目に移れます。追加、削除、非表示、平坦化などで対応する表示項目がない側は null です。

```csharp
foreach (var item in screen.Changes)
{
    if (item.Visibility == StructureChangeVisibility.Hidden) continue;
    var node = item.After ?? item.Before;
    Console.WriteLine($"{item.Change.Kind}  {node?.DisplayPath}  {item.Visibility}");
}
```

- `Visibility` は変更の全体を確認できれば `Visible`、一部なら `PartiallyVisible`、確認できなければ `Hidden` です。並べ替えが見えなくても一覧の項目は残るため、項目の有無とは別に確認します。
- 表示項目から変更へ戻るには `DirectChange` を使います。追加した明細の単価は、明細の追加に含まれます。単価の `DirectChange` は null で、`RelatedChange` は明細の追加を指します。null だった配送設定に値が入った場合、`IsBoundary` が true の配送設定で一件の変更となり、子の送料もその変更に含まれます。
- 数値の丸めなどで、値が異なるのに書式適用後の文字列が同じになった場合は `HasDisplayCollision` が true です。翻訳した注記を解析せずに判定できます。

### 左右で順序や階層を変える

[注文を日本語で表示する例](overview.ja.md#同じ変更を日本語と英語で表示する)の比較結果 `comparison` と表示設定 `japanese` を使います。両方の表示設定を同じ `japanese` から作ります。

たとえば変更後の送料だけを一段上に出す場合は、変更前と変更後の順に二つのスタイルを渡します。表示名、言語、書式、非表示の項目を左右それぞれで決められます。差分に絞るかどうかは比較全体で決まるため、`DifferencesOnly` は両側で揃えます。

```csharp
var compact = japanese.WithMember<Order>(nameof(Order.Shipping),
    new() { Flatten = true, FlattenSeparator = "・" });
var review = comparison.ForDisplay(japanese, compact);
foreach (var (leftNode, rightNode) in review.EnumeratePairs(StructureComparisonOrder.Before))
    Console.WriteLine($"{leftNode?.Depth} {leftNode?.Name} → {rightNode?.Depth} {rightNode?.Name}");
```

- `EnumeratePairs()` は変更後の表示順を保ちます。上の例は変更前を優先します。反対側だけにある項目は、その側で次に対応が取れる項目の直前に置きます。続く対応がなければ末尾に置きます。左右に同じ送料があっても、変更前の深さは 2、変更後は 1 です。
- 一つの表示ツリーや任意の表示項目から `EnumerateNodes()` を呼ぶと、起点を含めて親から子の順にたどれます。`Depth` は表示ツリーのルートを 0 とする深さです。`SourceIndex` は元の一覧での位置、`DisplayIndex` は表示上の親の中での位置です。どちらも 0 始まりです。先頭を隠すと、元の位置が 1 の明細が表示上は 0 になります。
- `node.GetSourceNode()` は表示前の項目を返します。`review.GetSourceNode(node, StructureSide.Before)` を使えば、変更後に見えている項目から、対応する変更前の項目が非表示でも元の値を取得できます。別の `ForDisplay` で得た項目はこの画面に属さないため、`GetCounterpart` と `GetSourceNode` は null を返します。追加した項目の変更前など、元から存在しない側は null です。元の一覧での位置は同じ引数で `review.GetSourceIndex(node, StructureSide.Before)` を呼びます。

[表示状態と左右の対応のテスト](../tests/DisplayContracts/DisplayChanges.cs) では、片側の非表示、平坦化、追加・削除と並べ替えの組み合わせを検証します。

> 表示ツリーは元の値や変更への参照を保持します。`GetSourcePath()` には実際のキーも含まれます。非表示にしてもアクセス制御はできません。画面を共有する前に渡すデータとキーを確認してください。

## 表示言語と数値書式

項目名には .NET の `Display`、送料の金額には `DisplayFormat` を付けます。[モデル](../tests/OrderExample/Order.cs) と [日本語](../tests/OrderExample/Labels.ja.resx)・[既定言語](../tests/OrderExample/Labels.resx) のリソースを参照してください。

- `UICulture` は見出し、項目名、列挙値の翻訳に使います。`Culture` は数値や日付の書式に使います。指定を省くと、それぞれスタイル作成時の `CurrentUICulture` と `CurrentCulture` を使います。
- `GetFields()` で最上位、`GetFields(parent)` で直下を取得できます。項目の `GetDisplayName(ja)` は注文がまだなくても呼び出せます。
- `DisplayFormat` の `DataFormatString` は値があるとき、`NullDisplayText` は値が null のときに使います。明細が存在しない場合は別の状態です。グループ全体に単一値用の表示書式は指定できません。

<a id="配送伝票だけで項目名と順序を変える"></a>

### 一つの帳票だけで項目名と順序を変える

[配送伝票の定義](../examples/OrderReview/ShippingNotice.cs) では、伝票番号を先に、送料を後に表示します。生成と Reflection で同じ属性を使えます。

| 変えたいもの | 指定例 | そのまま使える .NET の設定 |
|---|---|---|
| 固定の表示名 | `[StructureDisplayName("送料")]` | `Display.Order` と `DisplayFormat` |
| 言語ごとの表示名 | `[StructureDisplayName(typeof(ShippingNotice), nameof(ShippingNotice.FeeName))]` | `Display.Order` と `DisplayFormat` |
| 表示の順序 | `[StructureDisplayOrder(1)]` | `Display.Name` と `DisplayFormat` |

`FeeName` は `UICulture` を受け取る `public static string FeeName(CultureInfo ui)` です。伝票番号は `Display` の「No.」を使い、送料は日本語で「送料」、英語で「Shipping fee」と表示します。表示順は小さい値が先です。比較順や保存する項目 ID は変わりません。

## 見せ方を切り替える

[同じ注文を 8 通りに表示した例](../examples/OrderReview/tables.md) では、明細 7 の単価は半分、数量は 2 倍になりました。横持ちでは小計が同じだと分かり、縦持ちでは変わった項目だけを追えます。[表示例のコード](../examples/OrderReview/OrderLayouts.cs) で比較するのは最初の 1 回です。

| 読みたい内容 | レイアウト | 出力 |
|---|---|---|
| 注文の親子関係 | `Tree` | 単一入力は入れ子のリスト、比較は階層付きの表 |
| 項目の場所と値 | `Flat()` | 1 項目ずつ、親を含む名前と値を並べた表 |
| 配送と明細を別々に確認 | `Grouped()` | グループを見出しにした表 |
| 明細の単価・数量・小計 | `Flat(StructureTableShape.Wide)` | 明細ごとに 1 行、項目ごとに 1 列 |
| 変更のあった項目だけ | `Flat(StructureTableShape.Long)` | 明細と項目の組ごとに 1 行 |

`japanese` は [注文の例の表示設定](overview.ja.md#同じ変更を日本語と英語で表示する) です。配置を省くと、単一入力は階層表示、比較は表示パスと値の表になります。表の形は `Flat` と `Grouped` の両方で指定できます。グループ表の `Depth` はルートを 0 として数えます。明細の一覧が 1、その下の明細 7 が 2 です。`Depth` の既定値は 1 で、1 以上を指定します。

```csharp
var treeMarkdown = comparison.RenderMarkdown(japanese with { Layout = new StructureLayout.Tree() });
var grouped = comparison.RenderHtml(japanese with { Layout = new StructureLayout.Grouped() });
var wide = japanese with { Layout = new StructureLayout.Flat(StructureTableShape.Wide) };
var vertical = japanese with { Layout = new StructureLayout.Flat(StructureTableShape.Long) };
var byLine = japanese with { Layout = new StructureLayout.Grouped(StructureTableShape.Wide) { Depth = 2 } };
```

`comparison.After.RenderHtml(wide)` は変更後の値を並べます。`comparison.RenderMarkdown(vertical)` は変更した項目を縦に並べます。比較で変更のない値も見たいときは `DifferencesOnly = false` を指定します。

- 入れ子や別々の一覧は表を分け、要素同士を掛け合わせません。縦持ちでは出現順に書き出すため、子の一覧を挟むと親の続きは別表になります。
- 横持ちでは、同じ翻訳名でも元の項目が違えば別の列です。一つの明細だけに違う表示名を付けた場合も、その名前の列を分けます。同じ名前の列を読み分けるには `WithMember` で表示名を変えます。
- 横持ちで表示する値がない欄は、[左右の対応に応じて区別します](#横持ちの欄が空くとき)。空いた欄を埋めるために元の注文を読み直すことはありません。
- 横持ちは見出しを決めるために表示する値を保持し、空いた欄も出力します。変更がまばらなときや明細ごとに異なる表示名が多いときは縦持ちが適しています。

### 横持ちの欄が空くとき

[明細ごとの金額と注記の例](../tests/RenderContracts/TableContent.cs)では、金額が 15 から 20 に変わります。別の明細にも金額があり、両側で金額の列が残ります。`DifferencesOnly = false` で変更のない金額も表示し、`InlineValues = false` で左右の欄を分けています。明細 1 の金額を隠すときは、金額の経路を `HiddenPaths` に指定します。

| 画面の設定と入力 | 変更前 | 変更後 |
|---|---|---|
| 金額を両側に表示 | 15 | 20 |
| 変更前だけ金額を隠す | 未投影 | 20 |
| 変更後だけ金額を隠す | 15 | 未投影 |
| 同じ明細の金額を両側で隠す | 非表示 | 非表示 |
| 金額 72 の明細を追加する | 欠損 | 72 |
| 注記を null から空文字列に変える | (null) (null) | 空文字列 |

片側だけを隠し、対応する値が元のツリーに残っているときは、画面に出ていない側を「未投影」と表示します。両側とも同じ経路を非表示にすると、その明細で空いた欄は「非表示」になります。元から明細がない場合は「欠損」です。null の表示は値の書式と状態の注記を含みます。

## 項目の表示を調整する

[日英の帳票の例](overview.ja.md#同じ変更を日本語と英語で表示する)では、比較結果 `comparison` に日本語の表示設定 `japanese` を適用します。一つの表で配送グループの表示順を指定しても、ほかの帳票では元の設定を使えます。

```csharp
var byShipping = japanese.WithMember<Order>(nameof(Order.Shipping), new() { Order = 1 });
var table = comparison.RenderMarkdown(byShipping);
```

- `WithMember` は宣言した型とメンバー ID に合う全箇所、`WithPath` は元の経路の 1 箇所に適用します。翻訳された名前は ID に使いません。
- `new StructureLayout.Flat { UseFullPath = false }` で項目名だけを表示します。親を含める場合の区切りは `StructureStyle.PathSeparator` で指定します。`Flatten` は表示上の親を一段省き、`FlattenSeparator` で親と子の表示名をつなげます。
- 元の経路、[繰り返しの要素](collection-display.ja.md#辞書の値や配列の要素をまとめて表示する)またはメンバー、宣言型、項目の既定書式、共通数値書式の順で書式を探します。同じ範囲では `StructureSide.Before` や `After` に指定した書式が共通の書式に優先します。
- `StructureStyle.Labels` で、表のキー列の見出し（`Key`）、最上位の名前（`Root`）、左右の区切り（`InlineSeparator`）、状態の文言（`Hidden`、`NotProjected`、`Collapsed` など）もアプリの言語に合わせられます。
- 出力先を指定するときは `comparison.WriteMarkdown(writer, japanese)` または `WriteHtml` を使います。呼び出し元がライターを閉じます。

> `WithPath` や `WithMember` で同じ対象を再指定すると、その対象の設定全体を置き換えます。たとえば `Hidden = true` の後に `Label` だけを指定すると、項目が再び表示されます。両方を一つの `StructureItemStyle` にまとめるか、非表示にする経路を `HiddenPaths` に指定してください。

<a id="表示文字列で明細を探す"></a>

## 表示文字列で要素を探す

[自作の画面の例](#自作の画面に表示する)で作った日本語の表示設定を使います。表示文字列で探すときは、数値書式も条件の一部になります。

[項目選択の例](selection.ja.md) で取得した `fields` は `Order.StructureFields` です。

```csharp
var lines = fields.Lines;
var display = japanese with { NumberFormat = "N2" };
var byText = lines.WhereDisplayValue(lines.UnitPrice, display, text => text == "100.00");
var byValue = lines.Where(lines.UnitPrice, amount => amount >= 100m);
```

`byText` は画面に表示する共通書式で金額が「100.00」になる明細を選びます。`byValue` は元の数値を使います。比較では片側だけが一致する場合も変更前後の明細を調べるので、明細 7 の単価が 100 から 50 に変わったことを確認できます。

## 選んだ項目を次回も使う

ここで保存する `selected` は[注文の例](overview.ja.md#比較する項目を決める)で指定した送料、明細 7 の単価と小計です。キーや位置を使った選択を復元し、別の言語で表示できます。直前の `byText` と `byValue` のように関数を含む条件は保存できないので、[アプリの再起動時に組み立て直します](restart.ja.md)。

```csharp
var saved = selected.SaveSelection();
var restored = schema.RestoreSelection(saved);
var replay = restored.Compare(before, after);
```

> レコードの位置パラメーターでは `[property: StructureSchemaIgnore]` のように公開プロパティを対象にします。`field:` は非公開の格納先に付くため、公開プロパティの値は除外されません。`[StructureSchemaIgnore]` で単独の項目を除外しても、`[StructureSchemaKey]` を兼ねる値は行の見出しや経路に現れます。`ByKey` で選ぶと保存した JSON にもキーが含まれます。照合には共有してよい識別子を使ってください。

`saved` を更新後も使うときは[定義と照合規則を確認](restart.ja.md)します。帳票を共有するときは[出力形式と配置を選びます](rendering.ja.md)。
