# 要素の照合キーと表示名を分ける

[English](collection-display.md) ・ [ガイド一覧](README.ja.md)

同じ要素を追いながら、画面には分かりやすい名前を出せます。一覧の順番が変わる場合は、[照合に使うキーを決めて](keys.ja.md)から表示名を設定します。

[パッケージを追加したコンソールアプリ](quick-start.ja.md)の `Program.cs` に次の例を貼り付けます。商品名、元のキー、金額の順に確認できます。

[実行例の Cart と CartItem](../tests/DisplayContracts/CollectionDisplay.cs) を使い、商品 ID 11 の明細を商品名 A で表示します。表示名の変更や並べ替えがあっても、元の ID は `GetSourcePath()` で取得できます。

```csharp
using Immutive.StructuralView;
using System.ComponentModel.DataAnnotations;

var model = new Cart([new(11, "A", 10m), new(22, "B", 20m)], new() { ["A"] = 3 });
var lines = Cart.StructureFields.Lines;
var style = new StructureStyle()
    .WithMember(lines.Source, new()
    {
        DisplayKey = StructureDisplayKey.FromMember(lines.Source, lines.Product)
    })
    // The product name stays in the line heading, so hide its separate field.
    // 商品名は明細の見出しに残るため、独立した項目は隠す。
    .WithMember(lines.Product, new() { Hidden = true })
    .WithMember(lines.Amount, new() { UseDefaultFormat = false });

var screen = Cart.StructureSchema.Read(model).ForDisplay(style);
foreach (var item in screen.Root!.Children.First().Children)
{
    var amount = item.Children.Single(c => c.Name == "金額");
    Console.WriteLine($"{item.Name} / {item.GetSourcePath()[1].Key} / {amount.Text}");
}

[GenerateStructureSchema("cart")]
internal sealed record Cart(CartItem[] Lines, Dictionary<string, int> Stock);
internal sealed record CartItem([property: StructureSchemaKey] int Id, string Product,
    [property: Display(Name = "金額"), DisplayFormat(DataFormatString = "{0:F2}")] decimal Amount);
```

```text
A / 11 / 10
B / 22 / 20
```

B を A に変えると見出しは両方とも A になります。元のデータを開くときはキー 11 と 22 で区別してください。ここでは `Lines` を最初に表示するため先頭のグループを読めます。順序を変更できる画面では[元の経路と定義](selection.ja.md)を使います。

`FromMember` は要素の直下にある項目を参照します。この例では、`Product` を独立した項目として表示する代わりに、明細の見出しに使います。項目を非表示にしても、表示キーにはその値が現れます。選択に含まれず参照先がないときは元の要素名に戻ります。非表示を権限制御には使えません。

| 目的 | StructureItemStyle の指定 |
|---|---|
| 照合に使った ID を表示する | `DisplayKey = StructureDisplayKey.Identity` |
| 非表示や表示順の変更前の位置を表示する | `DisplayKey = StructureDisplayKey.SourceIndex` |
| 画面上の位置を 0 から付け直す | `DisplayKey = StructureDisplayKey.DisplayIndex` |
| キー付き一覧を表示位置で番号付けする | `CollectionDisplay = StructureCollectionDisplay.List` |
| 辞書の一つの要素をキーと値に分ける | `CollectionDisplay = StructureCollectionDisplay.Entries` |

例えば ID 11 と 22 の順に並ぶ明細で、先頭を隠すと、残る明細の `Identity` は `22`、`SourceIndex` は `1`、`DisplayIndex` は `0` です。

辞書を表示時に展開すると、取得した値も画面に表示されます。キーだけを調べたいときは[選択時に `AllKeys()` を指定](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs)します。

[辞書を展開した表](../tests/RenderContracts/DictionaryTables.cs)では、表示順を表す 0 始まりの番号でキーと値をまとめます。横持ちならキーと値を別の列に、縦持ちなら別の行に出力します。たとえば商品コード Tea の価格が 100 から 120 に変わると、横持ちの比較表では同じ行に「Tea → Tea」と「100 → 120」が並びます。

自作の画面で辞書の項目をたどる場合は、`StructureDisplayNode.Role` を調べます。展開した項目の親は `MapEntry`、キーは `MapKey`、値は `Node` です。表示位置や翻訳した名前に頼らずにキーと値を区別できます。

`WithType<T>` で型全体、`WithMember` でその型のメンバー、`WithPath` で一か所を指定できます。後者ほど優先します。同じ指定先への設定は置き換えです。`UseDefaultLabel`、`UseDefaultFormat`、`UseDefaultKeyFormat` を個別に false にすると、その項目の既定値だけを使わずに済みます。`ClearOrder = true` は指定された順序を解除します。

## 辞書の値や配列の要素をまとめて表示する

[料金の一覧の実行例](../tests/DisplayContracts/ElementStyles.cs) にある `Fees` を使い、既読のツリーに二つの画面用の設定を適用します。新しい商品が追加されてもキーごとに書式を登録する必要はありません。

`Program.cs` を次の例に置き換えてください。表示順に値を出力し、詳細画面ではキーも出力します。

```csharp
using Immutive.StructuralView;

var fields = Fees.StructureFields;
var plain = new StructureStyle().WithTypeFormat<int>((n, c) => n.ToString("D2", c));
var style = plain
    .WithMember(fields.Prices.Source, new StructureItemStyle
    {
        CollectionDisplay = StructureCollectionDisplay.Entries
    }.WithKeyFormat<string>((key, _) => "商品" + key))
    // Format the value 0007 independently of the key 商品A.
    // キーの「商品A」と値の「0007」を別々に書式化する。
    .WithElement(fields.Prices.Source, new StructureItemStyle()
        .WithFormat<int>((n, c) => n.ToString("D4", c)))
    .WithElement(fields.Amounts.Source, new StructureItemStyle()
        .WithFormat<int>((n, c) => n.ToString("D3", c)));

var tree = Fees.StructureSchema.Read(new Fees(
    new() { ["A"] = 7 }, [8], 9, [], new([]), new([])));
var summary = tree.ForDisplay(plain);
var details = tree.ForDisplay(style);
foreach (var view in new[] { summary, details })
    Console.WriteLine(string.Join(" / ", view.Values.Select(v => v.Text)));

[GenerateStructureSchema("fees")]
internal sealed record Fees([property: StructureSchemaMemberId("prices")] Dictionary<string, int> Prices,
    int[] Amounts, int Total, LineFee[] Charges, Charges Current, Charges Previous);
internal sealed record LineFee(int Amount);
internal sealed record Charges(int[] Amounts);
```

```text
08 / 09 / 07
008 / 09 / 商品A / 0007
```

`summary` では商品 A の値は `07`、料金は `08`、合計は `09` です。`details` ではキーが「商品A」、値が `0007`、料金が `008` に変わり、合計は `09` のままです。値の書式は個々の `WithPath`、`WithElement`、型の設定の順で優先します。キーの書式を `WithElement` にも指定した場合は、繰り返しの `WithMember` より優先します。左右の書式は `StructureSide.Before` と `StructureSide.After` で変えられます。

`WithElement` はルートの型と、そこから繰り返しに至るメンバー ID の並びで対象を決めます。`fields.Current.Amounts.Source` の設定は同じ型の `fields.Previous.Amounts.Source` に及びません。要素がグループの場合、その中の各値に同じ書式が伝わることもありません。別の繰り返しの内側を指定すると例外になります。特定の明細の一部分だけを変える場合は、実際の要素の位置で `WithPath` を指定してください。

[画面に出した値を帳票にする](rendering.ja.md)には、共有したい画面の表示ツリーを使います。
