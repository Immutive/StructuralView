# 選択の指定をデータベースの列に分けて保存する

[English](selection-parts.md) ・ [ガイド一覧](README.ja.md)

設定をまとめて読み書きするだけなら [JSON 一つで保存](restart.ja.md)できます。指定ごとに検索・更新したい場合に列に分けます。DB の読み書きはアプリが担当します。ここと例 24 では、メモリ上で逆順にデータを返して読み込みを再現します。

保存した設定を検索したいときは、項目の指定を分けて DB の列に保存します。選択番号と階層の深さも保存しておくと、DB がどの順番で返しても、元の指定を組み立てられます。

[例 24 で試す](https://immutive.github.io/StructuralView/ja/playground/?case=24)。出荷の順番が変わっても、キーで同じ出荷をたどれます。箱の順番が変わると、その時点の 2 箱目を読みます。

<a id="2-件の指定を-4-件の要素指定に分ける"></a>

## 入れ子の要素を選ぶ指定を階層ごとに分ける

出荷には、それぞれ箱ごとの数量があります。出荷 7 は 2 箱目だけ、出荷 100 は全箱の数量を選びます。選択番号（`SelectionIndex`）で 2 件の指定を区別します。

| `SelectionIndex` | 深さ 0・出荷 | 深さ 1・梱包数量 | 結果 |
|---|---|---|---|
| 0 | `ByKey(7)` | `ByIndex(1)` | 14 |
| 1 | `ByKey(100)` | `All()` | 10、20 |

どちらも同じ数量の項目を選ぶので、[選択番号で結果を分けます](keys.ja.md#取得件数が変わる指定を画面の行に戻す)。JSON 一つで保存する場合は[選択の保存と復元](keys.ja.md#保存した選択を復元する)をご覧ください。

## 保存する列

`Select` の戻り値から `ExportSelection()` で指定を取り出します。三つの表に共通の設定 ID を持たせ、表の名前はアプリで決めます。

| 単位 | 保存する列 | 順序 |
|---|---|---|
| 設定 | `Version`、ルートの `SchemaId`。例では末尾の欠落に気付けるよう項目数も保存 | 一件 |
| 選択した項目 | 選択番号、項目の `SchemaId` と `FieldId` | `Fields` の順。0 始まり |
| 繰り返しごとの指定 | 選択番号、深さ、繰り返しの `SchemaId` と `FieldId`、`Kind`、`Repetition`、`KeyPolicyId`、`Index`、キーの `CodecId`・`Version`・`Payload` | `Elements` の順。最も外側が深さ 0 |

設定 `S` を保存すると計 7 行になります。次の表では内容を抜粋しました。実際には `ExportSelection()` が返す ID を含め、上の表の全列を保存してください。 番号が二つある場合は、選択番号、深さの順です。

| 種別 | S 内の番号 | 内容 |
|---|---|---|
| 設定 | S | 形式 2、`dispatch`、指定 2 件 |
| 項目 | 0 | 数量 |
| 項目 | 1 | 数量 |
| 要素指定 | 0, 0 | 出荷、`ByKey`、`int32`、1、`"7"` |
| 要素指定 | 0, 1 | 数量、`ByIndex`、1 |
| 要素指定 | 1, 0 | 出荷、`ByKey`、`int32`、1、`"100"` |
| 要素指定 | 1, 1 | 数量、`All` |

項目は（設定、選択番号）、要素指定は（設定、選択番号、深さ）の組に一意制約を設け、その順で読み戻します。欠番や重複があれば元の設定を上書きしません。例 24 の画面では `SelectionIndex` に 1 を足します。#1 は 14、#2 は 10 と 20 の両方を返します。

拡張した項目は所属スキーマ ID が異なる場合があります。繰り返しを通らない項目の `Elements` は空です。`All` でも照合規則の `Repetition` と `KeyPolicyId` を保存します。規則 ID が新旧とも null のとき、関数の意味は照合できません。

| `Kind` | `Index` | `Key` |
|---|---|---|
| `All` | null | null |
| `ByIndex` | 選択前の 0 始まりの位置 | null |
| `ByKey` | null | キーの 3 列。出荷 7 なら `int32`、1、`"7"`。矩形配列の座標も同じ形式 |

`Payload` は元の文字列をそのまま保存します。整数の `7` と文字列の `"7"` は符号化方式が異なります。空文字、null、空白も区別します。文字列キーでは NUL も値の一部です。整数や座標では末尾の NUL、余分な先頭の 0、正の符号を拒否します。

## 一件の設定を保存し、読み直す

[コンソールアプリを作ってパッケージを追加](quick-start.ja.md#パッケージを追加する)します。`Program.cs` を次のコードで置き換え、プロジェクトのフォルダーで `dotnet run` を実行します。2 件の指定を復元すると、14、10、20 の 3 つの値を読み取れます。[保存列を組み立てるコード全文](../site/Scenarios/Case24.cs)ではキーも 3 列に分けて検査します。

```csharp
using System.Collections.Immutable;
using Immutive.StructuralView;

var schema = Dispatch.StructureSchema;
var shipments = Dispatch.StructureFields.Shipments;
var saved = schema.Select(
    shipments.ByKey(7).Quantities.ByIndex(1),
    shipments.ByKey(100).Quantities.All()).ExportSelection();

// Keep the selector columns together as a typed record. Both queries return reversed data.
// 要素指定の列を型付きレコードにまとめます。二つの結果はどちらも逆順です。
var items = saved.Fields.Select((f, n) => (n, f.SchemaId, f.FieldId)).Reverse();
var steps = saved.Fields.SelectMany((f, n) =>
    f.Elements.Select((step, depth) => (n, depth, step))).Reverse();

var ordered = items.OrderBy(f => f.n).ToArray();
var levels = steps.OrderBy(s => s.depth).ToLookup(s => s.n);
if (ordered.Length != saved.Fields.Count || ordered.Where((f, n) => f.n != n).Any() ||
    levels.Any(g => g.Key < 0 || g.Key >= ordered.Length || g.Where((s, d) => s.depth != d).Any()))
    throw new InvalidDataException("Check request numbers and depths.");

var fields = ordered.Select(f => new StructureSelectionField(f.SchemaId, f.FieldId,
    levels[f.n].Select(s => s.step).ToArray())).ToArray();
var restored = schema.RestoreSelectionParts(new(saved.Version, saved.SchemaId, fields));

var input = new Dispatch([new(100, [10, 20]), new(7, [3, 14])]);
foreach (var value in restored.Read(input).Values)
    Console.WriteLine($"{value.SelectionIndex} → {value.Value}");

[GenerateStructureSchema("dispatch")]
internal sealed record Dispatch(ImmutableList<Shipment> Shipments);
internal sealed record Shipment([property: StructureSchemaKey] int Id, ImmutableList<int> Quantities);
```

```text
0 → 14
1 → 10
1 → 20
```

`StructureSelectionParts` と `StructureSelectionField` は受け取った一覧をコピーします。入力も不変に保ち、改訂時には新しい入力を渡してください。

## 設定に不備があったら

正しい指定でも出荷が入力に存在しないときは、読み取り結果の `Missing` を表示し、設定を残します。キーの符号化方式や版を解釈できない場合は、入力を読む前に復元に失敗します。修正できるよう元の保存データを残してください。

| 確認する段階 | 対応 |
|---|---|
| 保存した列を読む | 件数、選択番号や深さの欠番・重複、項目がない要素指定を確認します。キーの 3 列はすべて埋めるか、すべて null にします。番号を振り直す前に不備を直してください。 |
| 定義と照合する | 選択前のスキーマで `RestoreSelectionParts` を呼びます。形式 2 では、入力を読む前にルート、項目、繰り返しの順序、指定方法、照合規則、キーの型と版を確認します。 |
| エラーを表示する | `StructureSelectionRestoreException.Errors` は不備のある指定ごとに最初のエラーを保存順で返します。設定全体の不備では `SelectionIndex` が null です。元の設定を保持し、該当する指定を直してから全体を復元します。 |
| 入力を読む | 入力の辞書の比較器で初めて分かるキーの重複を検出します。 |

保存と復元で使うスキーマを逆にすると `InvalidOperationException` が発生します。`Where`、`WhereDisplayValue`、null キー、標準の符号化方式がないキーを保存すると `NotSupportedException` が発生します。

JSON からの移行には `schema.RestoreSelection(json).ExportSelection()` を使います。形式 1 の `ByKey` と `All` は照合規則を確認できないため再選択します。単位や計算方法が変わり得る場合は[定義の比較](restart.ja.md)も行います。

## 検証する

[保存列の検査](../tests/SelectionContracts/SelectionColumns.cs)と[復元のテスト](../tests/SelectionContracts/SelectionParts.cs)を実行できます。[計測例](../benchmarks/StructuralView.Benchmarks/Restore.cs)では 1、16、128 件の指定の `export-parts` と `restore-parts` の時間と割り当て量を測ります。DB との入出力は含みません。

```sh
dotnet run --project tests/SelectionContracts -c Release -f net10.0
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --restore
```

モデルを更新するときは[新旧の定義を照合](restart.ja.md)してから、移行した内容を別の設定として保存します。
