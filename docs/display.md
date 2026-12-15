# 注文の表示と検索

[実行例](../examples/OrderReview/Program.cs) では、変更前に単価 100 の明細が、変更後に 50 になりました。どの値を比較するかは選択で決めます。どの順序で読者に見せるかは出力時に指定します。

## 送料を比較から外すか、表示だけで隠すか

[注文の例](../README.md#比較する項目を決める) では、明細 7 の単価と送料が変わりました。小計は同じです。

| 目的 | 操作 | `Changes` に残る変更 | 送料の取得 |
|---|---|---|---|
| 明細 7 の単価だけを調べる | `schema.Select(line.UnitPrice)` で絞ってから比較 | 単価の 1 件 | なし |
| 送料を含めて比較し、単価だけを見せる | 比較後に送料の経路を `HiddenPaths` に指定 | 単価と送料の 2 件 | 左右で各 1 回 |

送料を隠した表には「非表示の差分は1件です。」と表示されます。表示言語や項目の順序を変えても、送料の変更は `Changes` に残り、元のツリーから金額を参照できます。取得を避けたい項目は、最初に選択から外してください。

## 自作の画面に表示する

[注文の実行例](../examples/OrderReview/Program.cs) の `tree` は変更後の入力を読んだ結果、`comparison` は二つの注文の比較結果です。購入者向けの画面では送料を隠し、変更のあった単価を表示します。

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

> `GetSourcePath()` は元の位置と実際のキーを返します。非表示にしてもアクセス制御はできません。画面を共有する前に渡すデータとキーを確認してください。

## 表示言語と数値書式

項目名には .NET の `Display`、送料の金額には `DisplayFormat` を付けます。[モデル](../tests/OrderExample/Order.cs) と [日本語](../tests/OrderExample/Labels.ja.resx)・[既定言語](../tests/OrderExample/Labels.resx) のリソースを参照してください。

- `UICulture` は見出し、項目名、列挙値の翻訳に使います。`Culture` は数値や日付の書式に使います。
- `GetFields()` で最上位、`GetFields(parent)` で直下を取得できます。項目の `GetDisplayName(ja)` は注文がまだなくても呼び出せます。
- `DisplayFormat` の `DataFormatString` は値があるとき、`NullDisplayText` は値が null のときに使います。明細が存在しない場合は別の状態です。グループ全体に単一値用の表示書式は指定できません。

### 配送伝票だけで項目名と順序を変える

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

`japanese` は [README の表示設定](../README.md#同じ変更を日本語と英語で表示する) です。表の形は `Flat` と `Grouped` の両方で指定できます。グループ表の `Depth` はルートを 0 として数えます。明細の一覧が 1、その下の明細 7 が 2 です。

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
- 横持ちで表示する値がない欄は「未投影」、経路を明示して隠した欄は「非表示」です。値が null の場合や比較する片側に項目がない「欠損」と区別します。空いた欄を埋めるために元の注文を読み直すことはありません。
- 横持ちは見出しを決めるために表示する値を保持し、空いた欄も出力します。変更がまばらなときや明細ごとに異なる表示名が多いときは縦持ちが適しています。

## 項目の表示を調整する

```csharp
var byShipping = japanese.WithMember<Order>(nameof(Order.Shipping), new() { Order = 1 });
var table = comparison.RenderMarkdown(byShipping);
```

- `WithMember` は宣言した型とメンバー ID に合う全箇所、`WithPath` は元の経路の 1 箇所に適用します。翻訳された名前は ID に使いません。
- `new StructureLayout.Flat { UseFullPath = false }` で項目名だけを表示します。親を含める場合の区切りは `StructureStyle.PathSeparator` で指定します。`Flatten` は表示上の親を一段省き、`FlattenSeparator` で親と子の表示名をつなげます。
- 元の経路、メンバー、型の順で書式を探します。同じ範囲では `StructureSide.Before` や `After` に指定した書式が共通の書式に優先します。
- `StructureStyle.Labels` で、表のキー列の見出し（`Key`）、最上位の名前（`Root`）、左右の区切り（`InlineSeparator`）、状態の文言（`Hidden`、`NotProjected`、`Collapsed` など）もアプリの言語に合わせられます。
- 出力先を指定するときは `comparison.WriteMarkdown(writer, japanese)` または `WriteHtml` を使います。呼び出し元がライターを閉じます。

> `WithPath` や `WithMember` で同じ対象を再指定すると、その対象の設定全体を置き換えます。たとえば `Hidden = true` の後に `Label` だけを指定すると、項目が再び表示されます。両方を一つの `StructureItemStyle` にまとめるか、非表示にする経路を `HiddenPaths` に指定してください。

## 表示文字列で明細を探す

[項目選択の例](selection.md) で取得した `fields` は `Order.StructureFields` です。

```csharp
var lines = fields.Lines;
var display = japanese with { NumberFormat = "N2" };
var byText = lines.WhereDisplayValue(lines.UnitPrice, display, text => text == "100.00");
var byValue = lines.Where(lines.UnitPrice, amount => amount >= 100m);
```

`byText` は画面に表示する共通書式で金額が「100.00」になる行を選びます。`byValue` は元の数値を使います。比較では片側だけが一致する場合も両方の行を調べるので、明細 7 の単価が 100 から 50 に変わったことを確認できます。

## 選んだ項目を次回も使う

キーや位置で指定した項目は、次のように保存して別の言語で表示できます。任意の関数を含む選択は保存できません。

```csharp
var saved = selected.SaveSelection();
var restored = schema.RestoreSelection(saved);
var replay = restored.Compare(before, after);
```

> レコードの位置パラメーターでは `[property: StructureSchemaIgnore]` のように公開プロパティを対象にします。`field:` は非公開の格納先に付くため、公開プロパティの値は除外されません。`[StructureSchemaIgnore]` で単独の項目を除外しても、`[StructureSchemaKey]` を兼ねる値は行の見出しや経路に現れます。`ByKey` で選ぶと保存した JSON にもキーが含まれます。照合には共有してよい識別子を使ってください。
