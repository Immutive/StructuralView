# 並べ替えても同じ明細を追う

注文の明細が 7、8 の順から 8、7 の順に変わりました。先頭の明細を調べるなら `ByIndex(0)`、移動した明細 7 の単価を調べるなら `ByKey(7)` を使います。

## 一覧の照合方法を決める

- モデルを編集でき、いつも ID を使うなら、明細の ID に [`StructureSchemaKey` 属性](../tests/OrderExample/Order.cs) を付けます。
- すでに位置で照合するスキーマがあり、一部の用途で ID を使いたいなら、`WithKey` で新しいスキーマを作ります。
- 一覧自体を新しく定義するときは [`Repeat` にキー取得関数を渡します](views.md#属性が一つもないモデルを使う)。

## 生成した注文スキーマで ID を指定する

[この例の注文](../tests/StructuralView.ViewKeys/Program.cs) は、最上位に送料と明細一覧があり、各明細に ID と単価があります。生成時にはキーを指定していません。

```csharp
var fields = Order.StructureFields;
var generated = Order.StructureSchema;
var byId = generated.WithKey(fields.Lines.Source, fields.Lines.Id, policyId: "line-id");
var lines = byId.GetRepeat(fields.Lines.Source);
var chosen = byId.Select(fields.Shipping, lines.ByKey(7).Get(fields.Lines.Price));
```

`fields.Lines.Source` は元の定義で明細一覧を指します。`byId.GetRepeat(...)` からは新しい照合方法で同じ一覧を指定できます。送料もそのまま選べます。

| 操作 | 結果 |
|---|---|
| 元のスキーマで先頭の明細を取得 | 並べ替え後は明細 8 |
| `byId.Compare(before, after)` | 明細の並べ替えと明細 7 の単価変更 |
| `chosen.Compare(before, after)` | 単価 100 から 50 への変更 1 件。送料は同額 |

`WithKey` は、最上位で位置照合を使うオブジェクトの一覧に適用します。キーを指定してから、別のスキーマを組み合わせる `Extend` や `MapSource`、項目を絞る `Select` を使ってください。すでにキーがある一覧や入れ子の一覧を直接指定すると例外になります。

要素の直下の項目をキーにすると、照合に使った値をその項目の取得にも使えます。計算したキーには、項目の代わりに `line => ...` のような関数を渡します。関数の中で参照した値は、個々の項目の読み取りと独立に取得されます。キーには同じ一覧内で重複しない、null 以外の値を使います。

[割引と手数料のある注文の例](../tests/StructuralView.ViewKeys/OrderFlow.cs) では、明細 7 を ID で追い、その中の手数料を位置で選びます。計算した税額も含めて選択を保存し、生成と Reflection で同じ設定を使えます。

## 表記の違うコードを照合する

[属性のない型](views.md#属性が一つもないモデルを使う)でも同じ方法を使えます。次の例の `Invoice` には明細一覧 `Lines` があり、`CodeLine` のコード `Code` が照合キーです。

```csharp
var source = StructureSchema.From<Invoice>("invoice");
var originalRows = source.GetRepeat<CodeLine>("Lines");
var code = originalRows.Element.GetField<string>("Code");
var exact = source.WithKey(originalRows, code, StringComparer.Ordinal, "exact");
var ignore = source.WithKey(originalRows, code, StringComparer.OrdinalIgnoreCase, "ignore-case");
```

コード `a` の明細だけがあるとき、`ByKey("A")` で探すと `exact` は欠損、`ignore` は取得成功になります。照合規則を表す `policyId` を変えることで、その違いを保存した設定から検出できます。単価などの値の比較規則と、表示言語や書式はそれぞれ別に指定できます。

## 商品コードで価格表と出荷対象を調べる

[在庫の実行例](../examples/OrderReview/Stock.cs)では、商品 A の定価と販売価格、出荷対象の商品コードを選びます。商品コードが `A` から `a` に変わりました。辞書も集合も `StringComparer.OrdinalIgnoreCase` を使い、同じ商品として照合します。

`var fields = Stock.StructureFields;` として、次の 3 項目を `Stock.StructureSchema.Select(...)` に渡します。

| 調べる項目 | 生成された項目からの選択 | 変更前 | 変更後 | 結果 |
|---|---|---|---|---|
| 定価表 `Dictionary<string, decimal>` | `fields.Prices.ByKey("A")` | 100 | 100 | 変更なし |
| 商品台帳 `Dictionary<string, Product>` の販売価格 | `fields.Products.ByKey("A").Price` | 90 | 80 | 変更 1 件 |
| 出荷対象 `HashSet<string>` | `fields.Codes.All()` | A | a | 表記の変更 1 件 |

辞書ではキーで商品を対応付けてから、選んだ値を比較します。在庫数も 10 から 9 に変わりましたが、選んでいないので取得しません。集合では商品コード自身が値なので、照合後に表記の違いも検出します。変更前の経路には `A`、変更後には `a` が残ります。

### 選択方法と対応範囲

- 商品の販売価格をすべて選ぶには `fields.Products.All().Price`、出荷対象のうち商品 A だけを選ぶには `fields.Codes.ByKey("A")` を使います。値や表示文字列で絞るには `Where` や `WhereDisplayValue` を使います。辞書と集合には位置で指定する `ByIndex` はありません。
- 生成器は `Dictionary<TKey, TValue>` と `HashSet<T>` の宣言に対応します。辞書のキーは null 非許容の単一値、値は単一値または null 非許容のオブジェクトです。集合の要素には単一値を使います。オブジェクトの集合、リストやタプルを直接値に持つ辞書、再帰する辞書などは `SVGEN002` で知らせます。
- 手書きでは、定価表に `DictionaryValues`、商品の定義を渡す台帳に `Dictionary`、出荷対象に `SetValues` を使います。Reflection を使う場合は `StructureSchema.From<Stock>("stock")` から `GetRepeat<Product>("Products")` などで取得できます。
- `All()` と、文字列・`Guid`・8〜64 ビットの整数のキーを指定した `ByKey` は保存・復元できます。列挙型や null のキー、条件関数を含む選択の保存は `NotSupportedException` になります。辞書や集合の比較器は入力から取得するので、選択の JSON には含まれません。

### キーの有無と照合規則

[比較テスト](../tests/StructuralView.ViewKeys/CollectionKeys.cs)では、値に null を許す価格表も使い、生成・手書き・Reflection の結果を照合しています。

| 操作 | 取得・比較の結果 |
|---|---|
| 商品の追加順だけを逆にする | 変更なし |
| 価格表にコードがあり、単価が未確定 | `Present` で値は `null` |
| 価格表に指定したコードがない | `Missing` |
| 大文字小文字を区別する `Ordinal` で `A` から `a` に変わる | 辞書でも集合でも、全体を比較すると削除 1 件と追加 1 件 |
| 同じ内容で、左右の照合規則を `Ordinal` と `OrdinalIgnoreCase` にする | それぞれのコレクション全体が変更扱い |

独自の比較器で同じ照合規則を使う場合は、左右で同じインスタンスを共有してください。キーの照合には辞書の全項目を列挙しますが、商品 A の販売価格だけを選ぶと、ほかの商品の販売価格は取得しません。辞書と集合の列挙順は保証されません。表示順が必要なときはアプリ側で指定してください。

## 保存した選択を復元する

`SaveSelection()` で取得した JSON を保存し、選択前のスキーマの `RestoreSelection(json)` に渡します。スキーマ ID と項目の対応に加え、次の確認も入力を読む前に行われます。

| 設定 | 復元時の扱い |
|---|---|
| 同じ照合方法で、規則 ID も同じ | 項目があれば復元可能。`ByKey` では保存したキーを使えるかも検査 |
| 位置照合からキー照合へ変更、またはその逆 | `All()` を含めて拒否 |
| 規則 ID を追加、削除、変更 | 拒否。新しい規則で項目を選び直す |
| 保存時と復元時の両方で規則 ID が未指定 | 同じ照合方法なら復元可能。関数の意味は未確認 |
| 選んだ項目に至る経路以外の規則だけを変更 | 復元可能 |

`All()` は実行時には「今のスキーマの全要素」を指します。保存した場合は、前回と同じ規則で照合できるように、形式 2 で入れ子の各一覧の照合方法と規則 ID を記録します。`All()` 自体にはキーの値も型も含まれません。キーの型の変更は定義全体の比較で検出してください。

形式 1 の選択は単一値と `ByIndex` を現在の定義と照合して復元できます。`ByKey` は元の規則 ID を、`All` は位置かキーかを確認できないため、これらを含む選択は全体を拒否します。アプリで `ArgumentException` を受け取り、現在の定義での再選択を案内してください。

定義全体を検査する場合は、`ExportStructure(typeId)` で保存した定義同士を `Compare` し、違いの `Before.KeyPolicyId` と `After.KeyPolicyId` を確認します。各変更は `SchemaId` と `FieldId` で項目を識別します。親項目は `ParentSchemaId` と `ParentId` でたどれます。型を識別する `typeId` には版をまたいで同じ型に同じ名前を返す関数を使います。形式 1 の定義は読み込めますが、規則 ID は未指定として扱われます。

> キーの作り方や等価性の意味が変わったら、アプリ側で `policyId` も更新します。ライブラリは関数同士の等価性を判定しません。`StructureSchemaKey` 属性だけを使う場合、規則 ID は未指定です。

## 数量の型が変わった場合と、明細が見つからない場合

注文画面の設定を読み直すときは、保存した定義、選択、今回の注文を順に確認します。[実行例](../tests/SelectionContracts/Program.cs) の `CheckSavedFields` と `CheckRequestedRows` で次の違いを確認できます。

| 変更 | 入力を読む前に分かること |
|---|---|
| プロパティを改名し、項目 ID、親、型を維持した | 定義の差分はなく、選択を復元できる |
| 数量を `int` から `decimal` に変えた | 数量の選択を復元できても、定義の比較で型の変更が分かる |
| 数量の型を変え、金額を削除した | 定義の比較で変更と削除の両方が分かる。金額を含む選択の復元は失敗する |
| 送料を配送グループから注文の直下へ移した | `fee` という ID が同じでも、以前の経路で保存した選択は復元できない |

注文に明細があるかは入力を読んでから分かります。明細 10、7、9 の順に `ByKey` で単価を一つずつ選び、明細 7 だけが見つかると、`Values` は順に `Missing`、単価、`Missing` を返します。欠けた 2 件の `Path` はどちらも明細一覧までです。画面に「明細 10 がありません」と出すには、要求したキーを選択順で保持し、各結果に対応付けます。この方法は、1 回の指定で複数件を返す `All()` や条件による絞り込みには使えません。

## 設定画面で無効な指定をまとめて知らせる

画面上の指定ごとに `Select(指定).SaveSelection()` の結果と、点検したい項目の `SchemaId` と `Id` をアプリに保存します。明細の照合方法を点検するときは親の一覧の ID を使います。定義全体は一度だけ `ExportStructure` で保存します。

[注文画面の例](../tests/SelectionContracts/SelectionScreen.cs) では、まず新旧の定義を比較します。次に画面の順に一つずつ `RestoreSelection` を試し、復元できなかった指定と定義の差分を照合します。注文を読み取らずに、次の 3 件をまとめて案内できます。

| 画面上の位置 | 指定 | 確認できた変更 |
|---|---|---|
| 1 | 明細 7 の単価 | 明細の照合規則 ID が変わった |
| 3 | 送料 | 以前の親の下に送料がない |
| 4 | 金額 | 以前の項目 ID がない |

2 番目の明細数は復元できました。定義の差分だけでは、同じ意味の項目が別の場所に移ったのか、削除されたのかを区別できません。差分から原因が分からない場合は、保存した指定の確認を促します。

一括保存した選択の `RestoreSelection` が失敗すると、公開 API が返すのは `ArgumentException` です。例外の文面から指定位置を推測するのは避けてください。また、明細 7 の単価と全明細の単価はそれぞれ復元できても、両方を同じ `Select` に渡すと重複があるため拒否されます。

## 取得件数が変わる指定を画面の行に戻す

出荷 1 に明細 7 と 8 があるとき、[入れ子の一覧の例](../tests/SelectionContracts/SelectionScreen.cs) の `CheckOrigins` では次の 4 指定から 6 件を得ます。

| 指定 | 結果 |
|---|---|
| 出荷 1 の明細 10 の単価 | 欠損 |
| 出荷 1 の全明細の数量 | 2、3 |
| 出荷 1 の明細 9 の単価 | 欠損 |
| 全出荷のうち単価が 100 以上の明細の小計 | 200、450 |

一括の `Read` では出荷一覧の取得は 1 回です。値の `Path` から出荷や明細のキーをたどれますが、二つの欠損の `Path` はどちらも出荷 1 の明細一覧までです。`All()` や `Where` は 0 件のこともあるため、指定と値を先頭から一つずつ対応付けると行がずれます。

元の指定を確実に区別するには、指定ごとに `Select` と `Read` を行い、空の結果も含めて画面の行ごとに保持します。この例では出荷一覧を 4 回取得します。条件関数はアプリで再構築します。比較時は片側だけが条件を満たしても対応する両側の値が必要になるため、同じ指定の `Compare` で前後を追います。
