# 配列、フラグ、再帰する型の項目を選ぶ

[English](generated-shapes.md) ・ [ガイド一覧](README.ja.md)

倉庫の在庫表から一か所の数量を選び、配送オプションの変更と一緒に確認します。部品は組立先を経由して再び部品に戻る型です。入力には末端のある不変のデータを渡します。配列や辞書は評価結果を使い終えるまで、要素も含めて変更しません。

次のコードは、C# 14 で [`Immutive.StructuralView` パッケージを参照するコンソールアプリ](package-usage.ja.md)の `Program.cs` 全体です。[実行できる検証コード](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs)では、同じ選択を生成した定義と Reflection の定義の間で復元します。

```csharp
using System;
using System.Linq;
using Immutive.StructuralView;

var before = new Inventory(
    new int[,] { { 10, 17 } },
    Delivery.Tracked | Delivery.Frozen,
    new Part(1, new AssemblyPlan(new Part(5, null))));
var after = new Inventory(
    new int[,] { { 99, 18 } },
    Delivery.Tracked,
    new Part(1, new AssemblyPlan(new Part(3, null))));

var fields = Inventory.StructureFields;
var schema = Inventory.StructureSchema;
// Compare one cell, every set bit and just the component's quantity.
// 一つの座標、すべての有効なビット、子部品の数量だけを比較します。
var selected = schema.Select(
    fields.Stock.Cells.ByCoordinate(0, 1),
    fields.Options.All(),
    fields.Product.Assembly.Component.Quantity);

var saved = selected.SaveSelection();
var restored = schema.RestoreSelection(saved);
var comparison = restored.Compare(before, after);
Console.WriteLine(comparison.Changes.Count()); // 3

[GenerateStructureSchema("inventory")]
public sealed record Inventory(int[,]? Stock, Delivery Options, Part Product);

[Flags]
public enum Delivery : sbyte
{
    Tracked = 1,
    [StructureDisplayName("冷凍")] Frozen = sbyte.MinValue
}

public sealed record Part(int Quantity, AssemblyPlan? Assembly);
public sealed record AssemblyPlan(Part Component);
```

選んだ在庫は 17 から 18、子部品の数量は 5 から 3 に変わり、冷凍の指定が一つ外れます。座標 `(0, 0)` の在庫は選んでいないので変更に含まれません。

以降の `Stock`、`Warehouse`、`Routes` などは[検証コードのモデル](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs)です。別の型での選択例を試すときは、ファイル内の同名の型宣言と組み合わせてください。

| データの形 | 生成 | リフレクション | 手書き |
|---|---|---|---|
| 配列・矩形配列 | 添字または座標で選ぶ | 宣言した次元数と要素の型を確認 | 単一値なら `RepeatValues` または `GridValues` |
| 辞書・集合 | キーや集合の要素は単一値 | 読み取り時に入力の比較器を確認 | `Dictionary`、`DictionaryValues`、`SetValues` |
| モデル上の 2～7 要素の値タプル | `Item1` から `Item7` | 同じ実フィールドを参照 | 必要な取得関数と ID を登録 |
| 入れ子の一覧 | 外側から一段ずつ指定 | 各段のコレクション型を実行時に確認 | `Sequence` や `SequenceValues` を `Repeat` と組み合わせる |
| 再帰するモデル | 有限の経路を選ぶ | `maxDepth` で探索を制限 | 帳票の深さが決まっていれば必要な段だけ定義 |

保存した選択を[3 方式](schema-sources.ja.md)で共有する場合は、項目 ID、要素指定の順序、照合規則もそろえます。

## 配列の範囲と要素

### 一覧の要素がさらに一覧の場合

`ImmutableArray<ImmutableArray<int>>`、`List<List<int>>`、`IReadOnlyList<IReadOnlyList<int>>`、
`int[][]` では内側も繰り返しです。[在庫を比較する実行例](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs) の
`CheckNestedSequences` では `Stock.StructureFields.Batches.ByIndex(0).All()` で最初のまとまりの数量をすべて選びます。先頭の数量だけを選ぶには `Stock.StructureFields.Batches.ByIndex(0).ByIndex(0)` を使います。
同じ長さで数量が変われば `$.Batches[0][0]` で変更を検出します。要素の内容と順序が同じで容量だけが違えば変更は 0 件です。

位置で照合する各段では `All()` または `ByIndex(index)` を指定します。一番内側の要素がキー付きの明細なら
`Stock.StructureFields.Lines.ByIndex(0).ByKey(1).Price` で単価を選べます。明細のキーはその一覧の中で一意にします。
手書きの場合は `StructureSchema.SequenceValues<List<int>, int>("batch", out var quantities)` で内側を定義し、
外側の `Repeat` に渡します。さらにもう一段追加するときやオブジェクトを要素にするときは `StructureSchema.Sequence` を使います。

[商品コードを比較する例](../tests/SelectionContracts/StableIds.cs) の `CheckSequenceRules` では、
商品コードに固定 ID `sku` を付け、大文字と小文字を区別せずに比較し、大文字で表示します。
一覧の内側で商品をキーで選んでも、保存した選択を復元しても、`a` と `A` の変更は 0 件で、表示はどちらも `A` です。
配置先で項目 ID を付け直すには、`WithFieldId` で一覧の各段に `All()` を指定します。

一覧を直接 2〜32 段入れ子にする場合、内側の一覧までは位置で照合します。末端の要素には単一値か null 非許容のオブジェクトを使えます。オブジェクトには照合キーを指定できます。
途中に辞書や集合を挟む場合、末端がビット集合やキー付きの単一値の場合、直接入れ子の一覧を経由して再帰する場合は、
一段を名前付きのレコードに分けます。未対応の形状には `SVGEN002` が出ます。

### 矩形配列の場合

矩形配列は `Shape` と `Cells` を持つグループです。

- `fields.Stock.Shape` は各次元の下限と長さです。ある次元の長さが 0 でも範囲は残り、`fields.Stock.Cells.All()` の結果は 0 件です。
- `ByCoordinate(-2, 5)` のように実際の添字を次元順に渡します。下限が負なら負の添字も使えます。次元数が違うと選択時に失敗します。範囲外なら `Missing`、配列自体が null なら `NullAncestor` です。
- セルがオブジェクトなら `Warehouse.StructureFields.Locations.Cells.ByCoordinate(0, 0, 1).Count` のように項目まで選べます。

[配列の定義](../tests/StructuralView.ViewKeys/GridPlacement.cs)で `local` は `Network` から `Depot` へ、`dock` は `Depot` から `InventoryGrid` へ進む指定です。`bins` は `StructureGrid<InventoryGrid, int>` です。`bins.In(local.GroupOf(dock))` は `Local → Dock → Units` を指す `StructureGrid<Network, int>` を返します。この配列で座標を指定します。

**手書きの定義**では、配列を選ぶ前に棚までの経路を作ります。[在庫の例](../examples/Workflows/Inventory.cs)で入荷場を選ぶ式は `bins.In(local.GroupOf(dock))` です。`bins.In(dock).In(local)` は 2 回目の `In` で `ArgumentException` になります。[在庫の例を試す](https://immutive.github.io/StructuralView/ja/playground/?workflow=inventory)

<a id="配送オプションの変更"></a>

## フラグごとの変更を調べる

`[Flags]` は有効なビットを要素とする集合です。低いビットから順に、名前のないビットや宣言幅の符号ビットも一つずつ取得します。0 は空集合です。配送経路ごとにオプションがあれば `Routes.StructureFields.Stops.ByIndex(0).All()` で先頭の経路のビットを選びます。

`fields.Options.ByKey(Delivery.Frozen)` で一つのビットを指定して保存できます。有効な全ビットを追跡する場合や、[v0.3.0 と設定を共用する場合](compatibility.ja.md#v030-から更新する)は `All()` を保存します。

オプション全体を一つの変更として比較したい場合は、宣言を `[property: StructureSchemaScalar] Delivery Options` とし、`fields.Options` を選びます。単一値と集合では項目の種類が変わるので、保存した指定も選び直します。

[配送の実行例](../tests/StructuralView.ViewKeys/FlagSelections.cs)では、`Options.Both` は追跡と冷蔵の 2 ビットです。ビット集合で `Both` を一つのキーとして探すと `Missing` です。追跡に別名を付けても要素は重複しません。辞書では `Both` 自体が一つのキーです。通常の列挙型 `Zone` は名前のない値 3 も一つの値として保持します。null 許容のビット集合で `All()` を指定すると、null の場合は `NullAncestor`、0 の場合は空集合になります。

## 一覧の照合キーと要素の比較

`[StructureSchemaScalar]` で一つの値として扱う料金にも、`[StructureSchemaKey]` で照合用のコードを指定できます。[料金の実行例](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs)の `CheckScalarKeys` では、`Basket.StructureFields.Items.ByKey(7)` で料金コード 7 の値全体を選びます。同じ 2 件を入れ替えると、一覧全体では並べ替えが 1 件、コード 7 だけの比較では変更が 0 件です。料金額を変えると、コード 7 の値全体に変更が 1 件生じます。辞書の値や矩形配列の要素として同じ料金を使う場合は、辞書のキーや配列の座標で照合します。

## 継承した項目とタプル

[継承とタプルの実行例](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs) の `CheckEffectiveMembers` では、
基底の公開 `Id` を派生型の `internal new Id` が隠しています。キーの取得と値の取得は両方とも基底の公開宣言を使います。
派生型に同名の公開項目がある場合や、公開プロパティをオーバーライドした場合は派生型の宣言を使います。

モデルの項目と通常の一覧の要素にある 2〜7 個の要素の値タプルは、生成と Reflection のどちらでも `Item1`、`Item2` のような実フィールドで選びます。
例えば `(int A, int B) Pair` の 2 番目は `Entries.StructureFields.Pair.Item2` です。生成する場合、辞書の値、矩形配列の要素、8 個以上の要素を持つタプルには、名前を付けたレコードを使います。既存の辞書がタプルの値を持つ場合は、[手書きで項目名と取得方法を指定](../tests/StructuralView.ViewKeys/NamedPrices.cs)できます。

`Span<T>` など保持できない型を取得対象や照合キーに指定した場合は、`StructureSchemaScalar` を付けても `SVGEN002` が出ます。
読み取る必要がなければ `StructureSchemaIgnore` を指定して照合キーからも外します。[診断と別アセンブリでの検査](../tests/StructuralView.GeneratorTests/Program.cs)

## 再帰する枝の扱い

**辞書の値が名前のあるモデルなら、その型に戻れます。** `[GenerateStructureSchema("branch")]` を付けた `record Branch(Dictionary<string, Branch> Children, int Stock);` は生成できます。末端は空の辞書にします。`[GenerateStructureSchema("x")] record Model(Dictionary<int, List<int>> Items);` のように辞書の値が直接リストになると `SVGEN002` が出ます。リストを持つレコードを一つ挟んでください。型が再帰しても、入力中のオブジェクトから祖先への参照は作れません。[生成できる例](../tests/ExtensionScopes/RecursiveMap.cs)・[診断例](../tests/StructuralView.GeneratorTests/Program.cs)

生成した定義は型を繰り返し参照できます。型の定義を一度だけ組み立て、利用時に必要な深さを選びます。グループに加え、キー付きの一覧、辞書の値、矩形配列の要素を経由して同じ型へ戻ることもできます。`GetDescendants(maxDepth: 3)` のように、項目を列挙する深さは明示します。

実際の入力は[全体が非循環であること](design.ja.md#入力の不変性)が前提です。枝が祖先のオブジェクトに戻ると、その枝を評価した時点で `InvalidOperationException` が発生します。選択で通らない枝の循環を検出するために `Read` は使えません。別々の枝から同じ末端の部品を参照することはできます。

[生成器の診断と対処方法](../src/StructuralView.Generator/README.ja.md) · [v0.2.0 からの移行](compatibility.ja.md#v020-から更新する)

## 検証する

リポジトリのルートで次のコマンドを実行します。[テストの起動元](../tests/StructuralView.GeneratorTests/Program.cs)が上記の検証コードを独立した C# プログラムとしてコンパイルし、警告、誤ったキー型、非ゼロ下限、null、保存と復元、比較結果と表示を検査します。

```sh
dotnet run --project tests/StructuralView.GeneratorTests -c Release -f net10.0
dotnet run --project tests/StructuralView.GeneratorTests -c Release -f net11.0
```

項目が生成されない場合は[モデル側の診断を確認](../src/StructuralView.Generator/README.ja.md)します。
