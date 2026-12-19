# 並べ替えても同じ要素を追う

[English](keys.md) ・ [ガイド一覧](README.ja.md)

先頭にあった明細 7 が末尾へ移り、単価が 100 から 50 に下がりました。移動後にどの単価を取得しますか。

| 追跡対象 | 指定 | 明細 ID | 単価 |
|---|---|---|---|
| 同じ明細 | `ByKey(7)` | 7 → 7 | 100 → 50 |
| 先頭の位置 | `ByIndex(0)` | 7 → 8 | 100 → 20 |

[Playground で単価を変える](https://immutive.github.io/StructuralView/ja/playground/?case=48&value=50)

照合方法は一覧の定義で決めます。キーで照合する一覧に `ByIndex(0)` は指定できません。

<details>
<summary>注文、辞書、配列の検査を手元で動かす</summary>

[モデル、選択、保存と復元、結果の検査](../tests/StructuralView.ViewKeys/Program.cs)

```sh
dotnet run --project tests/StructuralView.ViewKeys -c Release -f net10.0
```

</details>

## 一覧の照合方法を決める

- モデルを編集でき、いつも ID を使うなら、明細の ID に [`StructureSchemaKey` 属性](../tests/OrderExample/Order.cs) を付けます。
- すでに位置で照合するスキーマがあり、一部の用途で ID を使いたいなら、`WithKey` で新しいスキーマを作ります。
- 一覧自体を新しく定義するときは [`Repeat` にキー取得関数を渡します](views.ja.md#属性が一つもないモデルを使う)。

<a id="明細の-id-を属性で宣言する"></a>

## 照合キーを属性で宣言する

注文の型に `[GenerateStructureSchema("orders")]` を付け、明細の `Id` に `[property: StructureSchemaKey]` を付けます。ID は注文の中で重複しない値にします。

```csharp
[GenerateStructureSchema("orders")]
public sealed record Order([property: StructureDisplayName("明細")] Line[] Lines);

public sealed record Line(
    [property: StructureSchemaKey] int Id,
    [property: StructureSchemaMemberId("price"), StructureDisplayName("単価")] decimal UnitPrice);
```

これで `Order.StructureFields.Lines.ByKey(7).UnitPrice` が明細 7 の単価を指します。`StructureSchemaMemberId` は項目の ID、`StructureDisplayName` は表示名を指定します。[ID で照合する演習の Program.cs 全文](package-usage.ja.md#明細を-id-で選ぶ)で比較結果を確認できます。

<a id="生成した注文スキーマで-id-を指定する"></a>

## 生成したスキーマにキーを指定する

[この例の注文](../tests/StructuralView.ViewKeys/Program.cs) は、最上位に送料と明細一覧があり、各明細に ID と単価があります。生成時にはキーを指定していません。

```csharp
var fields = Order.StructureFields;
var generated = Order.StructureSchema;
var byId = generated.WithKey(fields.Lines.Source, fields.Lines.Id, policyId: "line-id");
var lines = byId.GetRepeat(fields.Lines.Source);
var chosen = byId.Select(fields.Shipping, lines.ByKey(7).Get(fields.Lines.Price));
var before = new Order([new(7, 100), new(8, 20)], 500);
var after = new Order([new(8, 20), new(7, 50)], 500);
Assert(chosen.Compare(before, after).Changes.Single().After!.Value is 50, "price by ID");
var saved = chosen.SaveSelection();
```

`fields.Lines.Source` は元の定義で明細一覧を指します。`byId.GetRepeat(...)` からは新しい照合方法で同じ一覧を指定できます。送料もそのまま選べます。ここで使う `Assert` は[実行例](../tests/StructuralView.ViewKeys/Program.cs)の検査用関数です。

| 操作 | 結果 |
|---|---|
| 元のスキーマで先頭の明細を取得 | 並べ替え後は明細 8 |
| `byId.Compare(before, after)` | 明細の並べ替えと明細 7 の単価変更 |
| `chosen.Compare(before, after)` | 単価 100 から 50 への変更 1 件。送料は同額 |

`WithKey` は、最上位で位置照合を使うオブジェクトの一覧に適用します。キーを指定してから、別のスキーマを組み合わせる `Extend` や `MapSource`、項目を絞る `Select` を使ってください。すでにキーがある一覧や入れ子の一覧を直接指定すると例外になります。自己参照の一覧は、定義時にキーを指定してください。自己参照に対する `WithKey` はサポートしていません。

要素の直下の項目をキーにすると、照合に使った値をその項目の取得にも使えます。計算したキーには、項目の代わりに `line => ...` のような関数を渡します。関数の中で参照した値は、個々の項目の読み取りと独立に取得されます。キーには同じ一覧内で重複しない、null 以外の値を使います。例えば大文字小文字を区別しない比較器では、同じ一覧に `A` と `a` があれば重複です。

[割引と手数料のある注文の例](../tests/StructuralView.ViewKeys/OrderFlow.cs) では、明細 7 を ID で追い、その中の手数料を位置で選びます。計算した税額も含めて選択を保存し、生成と Reflection で同じ設定を使えます。

## 表記の違うコードを照合する

[属性のない型](views.ja.md#属性が一つもないモデルを使う)でも同じ方法を使えます。[`CheckPolicyChange` を含む例](../tests/StructuralView.ViewKeys/Program.cs) の `Invoice` には明細一覧 `Lines` があり、`CodeLine` のコード `Code` が照合キーです。

```csharp
var source = StructureSchema.From<Invoice>("invoice");
var originalRows = source.GetRepeat<CodeLine>("Lines");
var code = originalRows.Element.GetField<string>("Code");
var exact = source.WithKey(originalRows, code, StringComparer.Ordinal, "exact");
var ignore = source.WithKey(originalRows, code, StringComparer.OrdinalIgnoreCase, "ignore-case");
```

コード `a` の明細だけがあるとき、`ByKey("A")` で探すと `exact` は欠損、`ignore` は取得成功になります。照合規則を表す `policyId` を変えることで、その違いを保存した設定から検出できます。単価などの値の比較規則と、表示言語や書式はそれぞれ別に指定できます。

たとえば `ByKey("A")` の単価だけを選び、変更前後ともコードは `a`、単価は 100 → 120 とします。`ignore` では単価の変更 1 件、`exact` では両側とも指定したキーがなく、どちらの単価も読みません。

<a id="商品コードで価格表と出荷対象を調べる"></a>

## 辞書と集合をキーで調べる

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
- 生成器は `IReadOnlyDictionary<TKey, TValue>`、`IReadOnlySet<T>` と、それらを実装する `Dictionary<TKey, TValue>` や `HashSet<T>` などに対応します。辞書のキーは null 非許容の単一値、値は単一値または null 非許容のオブジェクトです。集合の要素には単一値を使います。オブジェクトの集合、リストやタプルを直接値に持つ辞書などは `SVGEN002` で知らせます。
- 実行時には入力からキーの比較器を取得します。比較器を特定できない独自実装や、対応しない並べ替え規則を使うと `NotSupportedException` になります。たとえば `SortedDictionary<string, decimal>` では `StringComparer.Ordinal` または `StringComparer.OrdinalIgnoreCase` を指定します。
- 手書きでは、定価表に `DictionaryValues`、商品の定義を渡す台帳に `Dictionary`、出荷対象に `SetValues` を使います。Reflection を使う場合は `StructureSchema.From<Stock>("stock")` から `GetRepeat<Product>("Products")` などで取得できます。
- `All()` と、文字列・`Guid`・列挙型・8〜64 ビットの整数のキーを指定した `ByKey` は保存・復元できます。null のキーや条件関数を含む選択の保存は `NotSupportedException` になります。辞書や集合の比較器は入力から取得するので、選択の JSON には含まれません。

**辞書の値が名前のあるモデルなら、その型に戻れます。** `[GenerateStructureSchema("branch")]` を付けた `record Branch(Dictionary<string, Branch> Children, int Stock);` は生成できます。末端は空の辞書にします。`[GenerateStructureSchema("x")] record Model(Dictionary<int, List<int>> Items);` のように辞書の値が直接リストになると `SVGEN002` が出ます。リストを持つレコードを一つ挟んでください。型が再帰しても、入力中のオブジェクトから祖先への参照は作れません。[生成できる例](../tests/ExtensionScopes/RecursiveMap.cs)・[診断例](../tests/StructuralView.GeneratorTests/Program.cs)

### キーの有無と照合規則

[比較テスト](../tests/StructuralView.ViewKeys/CollectionKeys.cs)では、値に null を許す価格表も使い、生成・手書き・Reflection の結果を照合しています。

| 操作 | 取得・比較の結果 |
|---|---|
| `Dictionary` の商品の追加順だけを逆にする | 変更なし |
| `OrderedDictionary` の商品 a、b を b、a に並べ替える | 全体、キーだけ、値だけのいずれも `Reordered` 1 件。商品 a だけを選ぶと変更なし |
| 価格表にコードがあり、単価が未確定 | `Present` で値は `null` |
| 価格表に指定したコードがない | `Missing` |
| 大文字小文字を区別する `Ordinal` で `A` から `a` に変わる | 辞書でも集合でも、全体を比較すると削除 1 件と追加 1 件 |
| 同じ内容で、左右の照合規則を `Ordinal` と `OrdinalIgnoreCase` にする | それぞれのコレクション全体が変更扱い |

独自の比較器で同じ照合規則を使う場合は、左右で同じインスタンスを共有してください。キーの照合には辞書の全項目を列挙しますが、商品 A の販売価格だけを選ぶと、ほかの商品の販売価格は取得しません。通常の辞書と集合の列挙順は、表示順の指定には使えません。表示順が必要なときはアプリ側で指定してください。

[順序付き辞書の例](../tests/ChangeReuse/CollectionSemantics.cs)では、宣言型が `IReadOnlyDictionary<TKey, TValue>` でも、実際の入力が `OrderedDictionary<TKey, TValue>` なら、両側の比較対象に残ったキーの相対順を調べます。x、a、b から a、y、b に変わった場合は x の削除と y の追加だけです。b、y、a に変わった場合は、a と b の並べ替えも検出します。通常の辞書から順序付き辞書への切り替えは、[グループの種類の変更](../tests/ChangeReuse/TreeNavigation.cs)として報告します。

## 保存した選択を復元する

計算項目を含む場合は、[再起動後に画面を開く手順と移行時の確認事項](restart.ja.md)も参照してください。項目の選択を復元できても、値の型や計算規則が変わっていることがあります。

`SaveSelection()` で取得した JSON を保存し、選択前のスキーマの `RestoreSelection(json)` に渡します。注文の例では `byId.RestoreSelection(saved)` で復元します。位置照合の `generated` では 2 番目の指定を復元できません。スキーマ ID と項目の対応に加え、次の確認も入力を読む前に行われます。

| 設定 | 復元時の扱い |
|---|---|
| 同じ照合方法で、規則 ID も同じ | 項目があれば復元可能。`ByKey` では保存したキーを使えるかも検査 |
| 位置照合からキー照合へ変更、またはその逆 | `All()` を含めて拒否 |
| 規則 ID を追加、削除、変更 | 拒否。新しい規則で項目を選び直す |
| 保存時と復元時の両方で規則 ID が未指定 | 同じ照合方法なら復元可能。関数の意味は未確認 |
| 選んだ項目に至る経路以外の規則だけを変更 | 復元可能 |

`All()` は実行時には「今のスキーマの全要素」を指します。保存した場合は、前回と同じ規則で照合できるように、形式 2 で入れ子の各一覧の照合方法と規則 ID を記録します。`All()` 自体にはキーの値も型も含まれません。キーの型の変更は定義全体の比較で検出してください。

形式 1 の選択は単一値と `ByIndex` を現在の定義と照合して復元できます。`ByKey` は元の規則 ID を、`All` は位置かキーかを確認できないため、これらを含む選択は全体を拒否します。アプリで [`StructureSelectionRestoreException`](#設定画面で無効な指定をまとめて知らせる) を受け取り、現在の定義での再選択を案内してください。

定義全体を検査する場合は、`ExportStructure(typeId)` で保存した定義同士を `Compare` し、違いの `Before.KeyPolicyId` と `After.KeyPolicyId` を確認します。各変更は `SchemaId` と `FieldId` で項目を識別します。親項目は `ParentSchemaId` と `ParentId` でたどれます。型を識別する `typeId` には版をまたいで同じ型に同じ名前を返す関数を使います。形式 1 の定義は読み込めますが、規則 ID は未指定として扱われます。

> キーの作り方や等価性の意味が変わったら、アプリ側で `policyId` も更新します。ライブラリは関数同士の等価性を判定しません。`StructureSchemaKey` 属性だけを使う場合、規則 ID は未指定です。

<a id="数量の型が変わった場合と明細が見つからない場合"></a>

## 型の変更と要素の欠損を区別する

注文画面の設定を読み直すときは、保存した定義、選択、今回の注文を順に確認します。[実行例](../tests/SelectionContracts/Program.cs) の `CheckSavedFields` と `CheckRequestedRows` で次の違いを確認できます。

| 変更 | 入力を読む前に分かること |
|---|---|
| プロパティを改名し、項目 ID、親、型を維持した | 定義の差分はなく、選択を復元できる |
| 数量を `int` から `decimal` に変えた | 数量の選択を復元できても、定義の比較で型の変更が分かる |
| 数量の型を変え、金額を削除した | 定義の比較で変更と削除の両方が分かる。金額を含む選択の復元は失敗する |
| 送料を配送グループから注文の直下へ移した | `MemberId` が `fee` のままでも、自動 ID が変わって復元できない。[固定 ID で移動する方法](stable-ids.ja.md)もある |

注文に明細があるかは入力を読んでから分かります。明細 10、7、9 の順に `ByKey` で単価を一つずつ選び、明細 7 だけが見つかると、`Values` は順に `Missing`、単価、`Missing` を返します。欠けた 2 件の `Path` はどちらも明細一覧までです。画面に「明細 10 がありません」と出すには、要求したキーを選択順で保持し、各結果の `SelectionIndex` で元の指定を引きます。[`All()` や条件による絞り込み](#取得件数が変わる指定を画面の行に戻す)は 1 回の指定から複数件を返すことがあるため、値の通し番号では元の指定を特定できません。

## 設定画面で無効な指定をまとめて知らせる

画面の順でまとめて `Select` に渡し、`SaveSelection()` の結果を一つ保存します。定義全体は `ExportStructure(typeId).ToJson()` で保存します。次に開くときは、定義の変更を点検し、選択前のスキーマで `RestoreSelection` を呼びます。[注文の例](../tests/StructuralView.ViewKeys/Program.cs)では `current` に位置照合の `generated`、`json` にキー照合で保存した `saved` を渡すと、2 番目の指定だけが不正になります。

```csharp
var problems = new List<string>();
try
{
    current.RestoreSelection(json);
}
catch (StructureSelectionRestoreException error)
{
    foreach (var item in error.Errors)
    {
        var where = item.SelectionIndex is int i ? $"{i + 1} 番目" : "設定全体";
        problems.Add($"{where} {item.FieldId} {item.Message}");
    }
}
```

`StructureSelectionRestoreException` は `ArgumentException` を継承します。一つでも不備があると復元全体が失敗します。読み込めた各指定について、最初の不備を保存順に `Errors` で受け取れます。`SelectionIndex` は 0 始まりです。JSON として読み込めない場合や設定全体の形式・版・スキーマが合わない場合は `null` です。`SchemaId` と `FieldId` は保存時の対象項目を特定できた場合に入ります。`Message` は説明用です。アプリで分岐するときは、番号や ID、定義の差分を使ってください。

[5 件の指定を点検するテスト](../tests/SelectionContracts/Program.cs) の `CheckSelectionFeedback` では、廃止した単価の ID、正しい単価、同じ指定の重複、数量の古い親 ID、整数の範囲外のキーを一括で復元します。1・3・4・5 番目が不備として返ります。入力の辞書が持つ比較器など、実際に読み取って初めて分かる重複は復元時には検出できません。

[注文画面の例](../tests/SelectionContracts/SelectionScreen.cs) では、画面の各指定に、点検したい項目の `SchemaId` と `Id` も残しています。明細の照合方法を点検するときは親の一覧の ID を使います。復元できなかった指定と定義の差分を照合すると、注文を読み取らずに次の 3 件を案内できます。

| 画面上の位置 | 指定 | 確認できた変更 |
|---|---|---|
| 1 | 明細 7 の単価 | 明細の照合規則 ID が変わった |
| 3 | 送料 | 以前の親の下に送料がない |
| 4 | 金額 | 以前の項目 ID がない |

2 番目の明細数には不備がありません。定義の差分だけでは、同じ意味の項目が別の場所に移ったのか、削除されたのかを区別できません。差分から原因が分からない場合は、保存した指定の確認を促します。

[同じ ID の役割が変わる例](../tests/SelectionContracts/SelectionScreen.cs)では、送料を注文に 1 回だけ追加する方法と、すべての注文に一括追加する方法を入れ替えます。宣言の ID `quote/Cost` が同じでも、定義の比較では同じ組に対して削除と追加が各 1 件あります。画面では `ToLookup(d => (d.SchemaId, d.FieldId))` で両方を残し、送料には「同じ ID の項目の役割が変わった」、廃止した税額には「以前の項目 ID がない」と案内します。選択の復元には保存した配置の ID を使い、規則の点検用には一括追加時の宣言の ID を記録します。

明細 7 の単価と全明細の単価はそれぞれ復元できても、両方を同じ `Select` に渡すと重複があるため拒否されます。

## 取得件数が変わる指定を画面の行に戻す

出荷 1 に明細 7 と 8 があるとき、[入れ子の一覧の例](../tests/SelectionContracts/SelectionScreen.cs) の `CheckOrigins` では次の 4 指定から 6 件を得ます。

| 指定 | 結果 |
|---|---|
| 出荷 1 の明細 10 の単価 | 欠損 |
| 出荷 1 の全明細の数量 | 2、3 |
| 出荷 1 の明細 9 の単価 | 欠損 |
| 全出荷のうち単価が 100 以上の明細の小計 | 200、450 |

一括の `Read` では出荷一覧の取得は 1 回です。値の `Path` から出荷や明細のキーをたどれますが、二つの欠損の `Path` はどちらも出荷 1 の明細一覧までです。`All()` や `Where` は 0 件のこともあるため、指定と値を先頭から一つずつ対応付けると行がずれます。

`StructureValue.SelectionIndex` はこの例では `0, 1, 1, 2, 3, 3` です。選択せずに全体を読んだ場合だけ `null` になります。指定ごとに空の結果も保持するには、[注文の例](../tests/StructuralView.ViewKeys/Program.cs)のように一括で読み取った値をまとめます。

`requests` は表の順に並べた 4 件の `StructureSelection<Shipment[]>` の配列です。`input` には [`CheckOrigins`](../tests/SelectionContracts/SelectionScreen.cs) の `before` を使います。出荷 1 に明細 7（100 × 2）と明細 8（150 × 3）があり、出荷 2 は空です。先頭の単価が欠損しても `columns[1]` には数量が 2 件入ります。

```csharp
var selected = schema.Select(requests);
var results = selected.Read(input).Values.ToLookup(v => v.SelectionIndex!.Value);
var columns = requests.Select((_, index) => results[index].ToArray()).ToArray();
```

条件関数はアプリで再構築します。比較では片側だけが条件を満たしても両側の値が必要になります。同じ `Compare` の `Before.Values` と `After.Values` で指定の位置を参照できます。

<a id="db-で明細キーと項目-id-を別々に管理する"></a>

## 要素のキーと項目 ID を別々に保存する

対象の一覧と整数キーが決まった画面なら、必要な ID、照合規則とキーを個別に保存できます。利用者が階層を選べる場合は[要素指定ごとに保存](selection-parts.ja.md)するか、[選択全体をまとめて保存](restart.ja.md)します。

[列設定の例](../tests/SelectionContracts/StoredColumns.cs) では、アプリが明細型、整数のキー、数量と単価の型を把握し、画面で指定された項目を実行時に結び付けます。保存した定義と現在の定義を比較し、変更があれば利用者に確認します。項目と親の ID を照合してから `ByKey` と `Get` で選択を作るため、選択の JSON を分解する必要はありません。

この例では、同じ比較内で取得できた単一値だけを `Path` で引けるようにします。表示行の `GetSourcePath()` や値の変更の `Path` から元の値を探し、`SelectionIndex` で列設定に戻ります。欠損、親の変更、別の比較への対応付けにはこの索引を使えません。入れ子の指定も含めて保存するには[選択を DB の列に分ける方法](selection-parts.ja.md#2-件の指定を-4-件の要素指定に分ける)を参照してください。

<a id="辞書のキーを選んで商品の増減を調べる"></a>

## 辞書のキーを選んで追加と削除を調べる

[`SelectKeys` の実行例](../tests/StructuralView.ViewKeys/Program.cs)のように、商品コードだけを比較するときは `AllKeys()` を使います。個々のコードの有無を調べるときは `Key("A")` です。どちらも商品側のプロパティを読みません。`ByKey("A").Price` で選ぶのはその商品の価格です。

```csharp
    var schema = Inventory.StructureSchema;
    var items = Inventory.StructureFields.Items;
    var codes = schema.Select(items.AllKeys());
    var price = schema.Select(items.Key("A"), items.ByKey("A").Price);
    var before = new Inventory(new(StringComparer.OrdinalIgnoreCase)
        { ["A"] = new(10m), ["B"] = new(20m) });
    var after = new Inventory(new(StringComparer.OrdinalIgnoreCase)
        { ["a"] = new(15m), ["C"] = new(30m) });

    foreach (var change in codes.Compare(before, after).Changes)
        Console.WriteLine($"{change.Kind} {change.Path[^1].Key}"); // B を削除、C を追加 / Remove B, add C

    var saved = price.SaveSelection();
    foreach (var value in schema.RestoreSelection(saved).Read(after).Values)
        Console.WriteLine(value.Value); // a と 15 / a and 15
```

モデルの定義です。

```csharp
[GenerateStructureSchema("inventory")]
public sealed record Inventory(Dictionary<string, StockProduct> Items);
public sealed record StockProduct(decimal Price);
```

辞書の比較器が `A` と `a` を同じキーとして扱うため、コード一覧の変更は B の削除と C の追加です。選択を復元して読むと、`Key("A")` では入力側の表記 `a`、`ByKey("A").Price` では `15` を取得します。存在しないキーは `Missing` になります。単一値の集合では `AllKeys()` と `Key(...)` はそれぞれ `All()` と `ByKey(...)` と同じです。

辞書のキーとその値は同じ論理位置です。キーと値を両方選ぶと、ツリーのその位置には値があり、`Values` ではキーと値を選択順に取得できます。`StructureValue.IsMapKey` が true の場合は取得したキーです。画面で項目を選ぶ場合は、辞書の定義の直下から `StructureFieldInfo.IsMapKey` でキー項目を探せます。

## 矩形配列のセルを座標で選ぶ

[生成コード](generated-shapes.ja.md) または Reflection で矩形配列の定義を作ると、配列の形状 `Shape` とセルの繰り返し `Cells` が得られます。`ByCoordinate` に各次元の実際の添字を順に渡します。下限が 0 以外でも同じです。[`ReadCell` の実行例](../tests/StructuralView.ViewKeys/Program.cs)では、下限がそれぞれ -2 と 4 なので、`(-2, 5)` は第 1 次元の先頭、第 2 次元の 2 番目を指します。

```csharp
    var schema = StructureSchema.From<int[,]>("locations");
    var cells = schema.GetRepeat<int>("Cells");
    var quantity = cells.Element.GetField<int>();
    var saved = schema.Select(cells.ByCoordinate(-2, 5).Get(quantity)).SaveSelection();

    var input = (int[,])Array.CreateInstance(typeof(int), [2, 3], [-2, 4]);
    input[-2, 5] = 17;
    var value = schema.RestoreSelection(saved).Read(input).Values.Single();
    Console.WriteLine(value.Value); // 17
```

配列の次元数と添字の個数が異なる指定は選択時に拒否されます。座標が入力の範囲外なら `Missing` です。取得したセルの `Path[^1].Key` は `IReadOnlyList<int>` として参照できます。[キーと座標のテスト](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs) では、定義から実行時に作った選択も同じ形式で保存できることを確認しています。

## 辞書の値が名前付きタプルの場合

商品 ID から `(string Name, decimal Price)` を引く場合は、[手書き定義の例](../tests/StructuralView.ViewKeys/NamedPrices.cs) のように `b.Scalar("Price", x => x.Price)` で価格の名前と取得方法を指定します。ソース上の名前と実際のフィールド名 `Item2` の二重登録を避けるため、生成器で辞書の値を宣言するときは名前のあるレコード型を使います。例では両方で商品 7 の価格を指定し、同じ選択を保存・復元できます。キーは整数です。タプルをキーとして保存する扱いとは別です。

## フラグを個別に比較するか、まとめて比較するか

[配送オプションの例](../tests/StructuralView.GeneratorTests/ShapeContracts.cs) は、符号付きの `[Flags]` 列挙型を扱います。[生成コード](generated-shapes.ja.md) と Reflection は有効な各ビットを集合の要素として扱い、名前のないビットも検出します。例えば追跡と冷凍を残し、値 4 のビットだけを外すと、4 の削除が 1 件になります。空集合は 0 件です。全ビットの `All()` も特定のビットの `ByKey(Delivery.Frozen)` も保存できます。[保存と復元の例](../tests/StructuralView.ViewKeys/FlagSelections.cs)では、辞書の複合値のキーや通常の列挙型のキーも扱います。v0.3.0 と設定を共用するときは[互換性の注意点](compatibility.ja.md#v030-から更新する)を確認してください。

オプションをまとめて 1 件の変更として扱う場合は、手書きの `Scalar` で列挙値を取得します。ビットの追加・削除の一覧が必要な画面とは、比較する単位が変わります。

同じ照合規則で別の名前を表示するには[表示キーを設定](collection-display.ja.md)します。
