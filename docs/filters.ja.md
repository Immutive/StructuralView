# 入れ子の値で一覧の要素を絞り込む

[English](filters.md) ・ [ガイド一覧](README.ja.md)

今回の明細と前回の明細が同じ型でも、どちらの明細に対する条件かを生成した型で区別できます。[パッケージを追加したコンソールアプリ](package-usage.ja.md)の `Program.cs` を次のコードで置き換えると、今回の商品 A の単価 5 と、前回のうち単価が 10 を超える明細の単価 50 を順に出力します。

```csharp
using Immutive.StructuralView;

var order = new Order([new(5, new("A")), new(8, new("B"))], [new(50, new("Z"))]);
var fields = Order.StructureFields;
var lines = fields.Lines;
var item = lines.Where(lines.Product.Code, code => code == "A").Price;

// Share the field definition here. Read the values from Previous.
// ここだけ共通の定義を使い、値は Previous から読みます。
StructureField<Line, int> price = lines.Price;
var previous = fields.Previous.Source.Where(price, value => value > 10).Get(price);
var selected = Order.StructureSchema.Select(item, previous);
foreach (var value in selected.Read(order).Values)
    Console.WriteLine(value.Value);

[GenerateStructureSchema("order")]
public sealed record Order(Line[] Lines, Line[] Previous);
public sealed record Line(int Price, Product Product);
public sealed record Product([property: StructureSchemaMemberId("sku")] string Code);
```

```text
5
50
```

出力は順に 5 と 50 です。最初の指定では商品コードを条件にして、別の項目である単価を取得しています。

- `lines.Product.Code` でグループ内の項目まで指定できます。メンバー ID が `sku` でも C# のプロパティ名を使います。`WhereDisplayValue` にも同じ指定を渡せます。
- `lines.Where(fields.Previous.Price, value => value < 6)` はコンパイルできません。同じ条件で二つの一覧を絞るときも、原則としてそれぞれの一覧の項目を渡します。
- 上の変数 `price` のように、あえて共通の項目定義として扱う場合は、`Source` で `StructureRepeat<Order, Line>` を取り出します。取得する値は `Source` を指定した一覧の値です。別の定義から来た項目は実行時に拒否します。
- さらに一覧の内側を調べるときは、外側の要素の範囲を先に指定して、内側の一覧にその一覧の条件を適用します。条件の型が区別するのは一覧までの定義上の経路です。実際に選んだキーや添字は含みません。

## 読み取りと比較の違い

`Read` はその入力で条件を満たす明細を返します。`Compare` は、対応する明細が片側だけで条件を満たす場合も、両側を比較します。単価が 50 から 5 に下がると、`value > 10` から外れても変更を追えます。今回と前回の一覧を一つの注文に収めたこの例では、`Read` で各一覧を別々に絞っています。[二つの注文を比較する例](selection.ja.md#先に読んだ注文と比較する)

別の `Program.cs` として次の例を実行してください。明細 7 は値下げで 100 未満になり、変更後だけを読むと 0 件です。ID で照合すると、変更前は条件を満たすので、値下げを 1 件検出できます。

```csharp
using Immutive.StructuralView;

var before = new Order([new(7, 120)]);
var after = new Order([new(7, 80)]);
var lines = Order.StructureFields.Lines;
var selected = Order.StructureSchema.Select(lines.Where(lines.Price, p => p >= 100).Price);
Console.WriteLine(selected.Read(before).Values.Count());
Console.WriteLine(selected.Read(after).Values.Count());
foreach (var change in selected.Compare(before, after).Changes)
    Console.WriteLine($"{change.Kind} {change.Before?.Value} -> {change.After?.Value}");

[GenerateStructureSchema("order")]
public record Order(Line[] Lines);
public record Line([property: StructureSchemaKey] int Id, int Price);
```

```text
1
0
Modified 120 -> 80
```

`Where` と `WhereDisplayValue` の条件には関数を使うため、`selected.SaveSelection()` は `NotSupportedException` を投げます。再起動後にも同じ条件を使う場合は、しきい値などをアプリ側で保存し、条件を組み立て直します。[選択の再構築](restart.ja.md)

[別アセンブリからの正しい使い方と誤用を両方検査する例](../tests/StructuralView.GeneratorTests/ConditionContracts.cs)では、再帰する明細の子や別のグループにある一覧の指定も確認しています。

[再起動後も条件を使う](restart.ja.md)には、しきい値をアプリで保存し、条件式を作り直します。
