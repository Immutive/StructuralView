# Reflection で値を読み、ツリーを表示する

[English](tree.md) ・ [ガイド一覧](README.ja.md)

明細 7 の小計・単価と送料をインデントで表示します。比較で変わった項目だけを見たいときは [差分の表](../examples/OrderReview/order.md) が便利です。ここでは **変更後のツリー** を読み、変わらなかった小計も載せます。

[実行例の全コード](../examples/OrderTree/Program.cs)は[注文モデルとサンプルデータ](../tests/OrderExample/Order.cs)を使います。

```text
明細
  [Id=7]
    小計 = 100.00
    単価 = 50.00
配送
  送料 = 1,500.50
```

## 型とメンバー名で選ぶ

モデルを直接編集できないときは、`StructureSchema.From<T>` で公開メンバーと属性を読みます。[注文モデル](../tests/OrderExample/Order.cs) の明細は `[StructureSchemaKey]` が付いた `Id` で照合します。Reflection で読むために `[GenerateStructureSchema("orders")]` や `partial` を付ける必要はありません。[属性が一つもない場合のキーの指定](views.ja.md#属性が一つもないモデルを使う)もできます。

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

<a id="明細の識別と項目名を分ける"></a>

## 要素のキー、項目 ID、表示名の違い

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

`[field: StructureSchemaIgnore]` は値を格納する非公開フィールドに付きます。パッケージの[アナライザー](../src/StructuralView.Generator/StructureAttributeTargetAnalyzer.cs)は既定で情報診断 `SVGEN004` を出します。ビルドが成功しても、公開プロパティ `InternalCost` はどちらのスキーマにも残り、原価を読み取れます。自分で宣言した公開フィールドを除外する場合は、そのフィールドに直接 `[StructureSchemaIgnore]` を付けます。

## 各ノードを出力する

`RenderTree` は論理ツリーをたどる簡易例です。`tree` は[変更後の注文](#型とメンバー名で選ぶ)、`ja` は `CultureInfo.GetCultureInfo("ja-JP")` です。現在値だけなら `selected.Read(after)` で十分です。この例では注文の型が分かっているため整数キーを明細 ID と解釈できます。別の経路では位置や座標も使います。

実際の画面で翻訳、書式、表示範囲を反映するには [`ForDisplay`](display.ja.md#自作の画面に表示する) を使います。空欄の理由を説明するには、`tree.Values` の各値について `value.Value` を見る前に `value.Status` を確認してください。

| 状態 | 画面で説明する内容 |
|---|---|
| `Missing` | 指定した要素がありません。 |
| `NullAncestor` | 途中の親が null です。 |
| `Present` で値が null | 項目に到達し、その値が null です。 |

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

            // Read only scalar values and format every amount with two decimal places.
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

この例は単価や小計も含めて、金額をすべて小数点以下 2 桁にそろえます。`GetDisplayName` は項目名を翻訳します。値の書式、改行、インデントはこの関数が決めます。ライブラリの表示設定をまとめて適用する [Markdown・HTML 出力](display.ja.md) とは独立しています。

[実行例](../examples/OrderTree/Program.cs)は同じ選択を生成版でも復元し、両方のツリーを日本語と英語で照合します。[必要な SDK とランタイム](verification.ja.md#通常の検証)を用意し、リポジトリのルートから実行します。

```sh
dotnet run -c Release --project examples/OrderTree -f net10.0
```

> Reflection は実行時に型情報を使います。Native AOT では [生成したスキーマ](overview.ja.md#比較する項目を決める) または取得関数を登録したスキーマを使用してください。

<a id="明細を起点に単価を探す"></a>

## 一つの要素を起点に値を探す

[項目を選ぶ例](#型とメンバー名で選ぶ)では、変更後のツリー `comparison.After` を `tree` に代入しています。キーで明細 7 を探し、その明細からの相対位置で単価 50 円を読み取ります。

```csharp
var linePath = StructurePath.Root.AppendMember(nameof(Order.Lines)).AppendKey(7);
var pricePath = linePath.AppendMember(nameof(Line.UnitPrice));
if (tree.TryGetNode(linePath, out var row))
{
    var relative = pricePath.RelativeTo(row.Path);
    if (!row.TryGetNode(relative, out var price) || price.Value is not 50m)
        throw new InvalidOperationException("明細 7 の単価を確認してください。");

    var values = row.EnumerateScalars().ToArray();
    if (values.All(item => item.Path.LastSegment?.MemberId != nameof(Line.UnitPrice)))
        throw new InvalidOperationException("単価が明細に含まれていません。");
}
else throw new InvalidOperationException("明細 7 がありません。");
```

`row.EnumerateNodes()` は明細自身から始め、子を先頭から深さ優先でたどります。`EnumerateScalars()` はそのうち単一値のノードだけを返します。ここでは選択した単価と小計です。検索や列挙で得たノードの `Path` は、常に元のツリーのルートからの位置です。

| 目的 | 操作 |
|---|---|
| 位置で照合する一覧の 3 番目を指定する | 一覧の位置に `AppendIndex(2)`。選択前の添字を使う |
| 明細から単価への相対位置を注文からの位置に戻す | `linePath.Concat(relative)` |
| 手元の経路要素を再利用する | `StructurePath.Create(segments)` でルート側から組み立てる。1 要素の追加は `Append(segment)` |
| 末尾の項目から順に上へたどる | `pricePath.LeafFirst()` |

`AppendKey` ではキーの宣言型、比較器、規則 ID を対象の一覧に合わせます。たとえば `AppendKey("A", StringComparer.OrdinalIgnoreCase, "code")` で、同じ規則を使う一覧の「a」を探せます。すでに取得したパスを使うと、照合規則も引き継げます。位置が同じかどうかは `Equals` で調べます。指定した祖先の配下にない位置を `RelativeTo` に渡すと `ArgumentException` になります。

## 空の一覧や変更の理由を調べる

明細一覧のノードなら、明細が 0 件でも `GroupKind` は `KeyedSequence`、`KeyType` は `typeof(int)` です。一覧自体が null のときは単一値のノードになり、どちらも null です。

- 順序がある一覧の削除では `change.BeforeIndex`、追加では `change.AfterIndex` から、各入力での 0 始まりの位置が分かります。キーで絞り込んだ場合も選択前の位置です。順序を比較しない辞書や集合ではどちらも null です。
- 辞書のキーの照合規則が変わると、辞書全体が `Modified` になり、`change.PolicyChanges` に `StructureCollectionPolicyChange.KeyEquality` が含まれます。グループの種類、値の比較規則、順序の規則の変更もフラグで区別できます。金額だけが変わったときや、同じ規則で明細を並べ替えたときは `None` です。

[検索と比較のテスト](../tests/ChangeReuse/TreeNavigation.cs)では、異なるキー表記の照合、選択後の元位置、複数の比較規則が同時に変わる場合を確認しています。

変更前後を並べるには[表示ノードから相手側を探します](display.ja.md#自作の画面に表示する)。
