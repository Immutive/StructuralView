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
