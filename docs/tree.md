# 注文を Reflection で読み、自分でツリーを表示する

明細 7 の小計・単価と送料をインデントで表示します。比較で変わった項目だけを見たいときは [差分の表](../examples/OrderReview/order.md) が便利です。ここでは **変更後のツリー** を読み、変わらなかった小計も載せます。

```text
明細
  [Id=7]
    小計 = 100.00
    単価 = 50.00
配送
  送料 = 1,500.50
```

## 型とメンバー名で選ぶ

モデルを直接編集できないときは、`StructureSchema.From<T>` で公開メンバーと属性を読みます。[注文モデル](../tests/OrderExample/Order.cs) の明細は `[StructureSchemaKey]` が付いた `Id` で照合します。Reflection で読むために `[GenerateStructureSchema]` や `partial` を付ける必要はありません。[属性が一つもない場合のキーの指定](views.md#属性が一つもないモデルを使う)もできます。

```csharp
var schema = StructureSchema.From<Order>("orders");
var cost = schema.GetField<decimal>(nameof(Order.Shipping), nameof(ShippingOptions.Cost));
var lines = schema.GetRepeat<Line>(nameof(Order.Lines));
var line = lines.ByKey(7);
var selected = schema.Select(
    cost,
    line.Get(lines.Element.GetField<decimal>(nameof(Line.UnitPrice))),
    line.Get(lines.Element.GetField<decimal>(nameof(Line.Subtotal))));

var before = OrderCase.Before();
var after = OrderCase.After();
var comparison = selected.Compare(before, after);
StructureTree tree = comparison.After;
```

`GetField<decimal>` はメンバー ID を親から順にたどり、値の型を注文を読む前に検査します。ここではメンバー ID がプロパティ名と同じなので `nameof` を使えます。

変更後の値のツリー `StructureTree` は `comparison.After` から再利用できます。一つの注文だけを表示するなら `selected.Read(after)` でも同じ型のツリーが得られます。

## 明細の識別と項目名を分ける

[別の注文モデル](../examples/OrderReview/StoredOrder.cs) では、単価のプロパティ名に依存せず、同じ項目を再び選べるようにしています。ここでは `var storedLines = StructureSchema.From<StoredOrder>("orders").GetRepeat<StoredLine>("Lines");` で明細の定義を取得します。

| 目的 | モデルに付ける属性 | この例での使い方 |
|---|---|---|
| 注文の定義を識別する | `[GenerateStructureSchema("orders")]` | Reflection の場合も `StructureSchema.From<StoredOrder>("orders")` で同じ ID を指定 |
| 並べ替え後も同じ明細を追う | `Id` に `[StructureSchemaKey]` | `ByKey(7)` で明細 7 を指定 |
| 同じ親の下で単価を識別する | `UnitPrice` に `[StructureSchemaMemberId("price")]` | `storedLines.Element.GetField<decimal>("price")` で参照 |
| 比較や取得の対象から原価を外す | `InternalCost` に `[StructureSchemaIgnore]` | スキーマから除外され、取得時に原価を計算しない |
| 画面の項目名を指定する | `UnitPrice` に `[StructureDisplayName("単価")]` | 表示名を変えても同じ選択を復元できる |

この単価の `MemberId` は `price` です。項目の `Id` は親の経路を含む `auto:m:Lines/e/m:price` になります。どの明細を読むかは選択時に指定します。

### レコードの原価を除外する

位置引数からプロパティを生成するレコードでは、[明細の例](../examples/OrderReview/StoredOrder.cs)のように `[property: StructureSchemaIgnore] decimal InternalCost` と書きます。生成したスキーマでも Reflection でも、原価は読み取りや比較の対象から外れます。

`[field: StructureSchemaIgnore]` は値を格納する非公開フィールドに付きます。コンパイルは警告なしで通りますが、公開プロパティ `InternalCost` はどちらのスキーマにも残り、原価を読み取れます。自分で宣言した公開フィールドを除外する場合は、そのフィールドに直接 `[StructureSchemaIgnore]` を付けます。

## 各ノードを出力する

`RenderTree(tree.Root, ja, ja)` のように、ツリーと項目名の言語、値の書式に使うカルチャを渡します。グループなら子に進み、単一値ならその場で表示します。明細の ID は位置情報から取得します。

```csharp
static string RenderTree(StructureNode root, CultureInfo uiCulture, CultureInfo culture)
{
    using var output = new StringWriter(culture) { NewLine = "\n" };
    WriteChildren(root, "");
    return output.ToString();

    void WriteChildren(StructureNode parent, string indent)
    {
        foreach (var node in parent.Children)
        {
            var label = node.Path[^1].Key is int id
                ? FormattableString.Invariant($"[Id={id}]")
                : node.GetDisplayName(uiCulture);
            output.Write(indent + label.ReplaceLineEndings(" "));
            if (node.Kind == StructureNodeKind.Group)
            {
                output.WriteLine();
                WriteChildren(node, indent + "  ");
                continue;
            }

            // 単一値だけを読み、金額はすべて小数点以下 2 桁でそろえる。
            var text = node.Value switch
            {
                null => "(null)",
                decimal amount => amount.ToString("N2", culture),
                var value => Convert.ToString(value, culture) ?? ""
            };
            output.WriteLine(" = " + text.ReplaceLineEndings(" "));
        }
    }
}
```

この例は単価や小計も含めて、金額をすべて小数点以下 2 桁にそろえます。`GetDisplayName` は項目名を翻訳します。値の書式、改行、インデントはこの関数が決めます。ライブラリの表示設定をまとめて適用する [Markdown・HTML 出力](display.md) とは独立しています。

[実行例の全コード](../examples/OrderTree/Program.cs) は同じ選択を生成版でも復元し、両方のツリーを日本語と英語で照合します。

```sh
dotnet run -c Release --project examples/OrderTree -f net10.0
```

> Reflection は実行時に型情報を使います。Native AOT では [生成したスキーマ](../README.md) または取得関数を登録したスキーマを使用してください。
