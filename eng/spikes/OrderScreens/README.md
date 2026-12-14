# 同じ注文を 4 つの形で使う

明細 7 と 8 が入れ替わり、単価と送料も変わりました。一度の比較から、購入者の注文ツリー、単価の変更一覧、配送担当者のカード、外部システムに渡す金額データを作ります。

![購入者向けのツリーと差分、配送カード、価格データ](preview.png)

[実行例](Program.cs) ／ [アプリ側の型への変換](Screens.cs) ／ [表示用 API の試作](../../../src/StructuralView/StructureDisplayTree.cs)

```sh
dotnet run --project eng/spikes/OrderScreens -c Release -f net10.0 -- orders.html
```

生成した `orders.html` を開き「社内向け」を選ぶと、項目名や数値の表示が変わります。コードを開くと各データの取り出し方を確認できます。画面はアプリ側で作りました。①〜③ の `ForDisplay` は試作、④ は現行の API です。

## 最初に比較する

```csharp
var fields = Order.StructureFields;
var chosen = Order.StructureSchema.Select(fields.Shipping.Cost, fields.Lines.All().UnitPrice);
var comparison = chosen.Compare(before, after);
```

左右の単価がそれぞれ変わり、並べ替え、送料の変更と合わせて 4 件です。購入者向けには送料を隠します。

```csharp
var customer = new StructureStyle { UICulture = ja, Culture = ja, NumberFormat = "N0", PathSeparator = "・" }
    .WithMember<Order>("Lines", new StructureItemStyle().WithKeyFormat<int>((id, _) => $"明細 {id}"))
    .WithMember<Order>("Shipping", new() { Hidden = true });
```

## ① ツリー部品のデータに変換する

```csharp
var root = comparison.After.ForDisplay(customer);
var items = root is null ? [] : root.Children.Select(Screens.ToItem).ToArray();
```

`ForDisplay` は親子関係と表示順を決め、`Name` に翻訳済みの項目名、`Text` に書式適用後の値を設定します。アプリの `TreeItem` には、見出し、値、子の配列だけをコピーします。画面の開閉や選択状態はアプリが扱います。

```csharp
internal static TreeItem ToItem(StructureDisplayNode node) => new(
    node.Name, node.Kind == StructureNodeKind.Scalar ? node.Text : null,
    node.Children.Select(ToItem).ToArray());
```

## ② 変更後の順で単価を並べる

```csharp
var changes = comparison.ForDisplay(customer);
var rows = Screens.Rows(changes).ToArray();
```

| 明細 | 変更前 | 変更後 | 判定 |
|---|---:|---:|---|
| 8 | 25 | 25 | 変更（表示値一致） |
| 7 | 100 | 50 | 変更 |

明細 8 の元値は 25.1 → 25.4 です。表示文字列を比較すると変更を見落とします。左右の対応は `changes.GetCounterpart(line)` で取得します。名前が同じでも、順番が違っても、比較で照合した結果を使います。

この一覧は単価だけを選んだ明細用です。単価と数量の両方が必要なら、明細の子をたどり、`GetSourcePath()` の末尾の `MemberId` で列に振り分けます。明細の変更、並べ替え、非表示があるため、行の数から変更件数は決まりません。

別の更新で 9 を追加し、8 を削除した場合です。追加と削除の子も開けるようにしたので、その単価を表示できます。

| 明細 | 変更前 | 変更後 | 判定 |
|---|---:|---:|---|
| 9 | — | 70 | 追加 |
| 8 | 25 | — | 削除 |

削除された明細は変更前のツリーから拾います。相手が表示されないだけでも `GetCounterpart` は null を返すため、追加・削除は `ChangeKind` で判定します。

## ③ 担当者に送料を 1 件だけ見せる

```csharp
var office = comparison.ForDisplay(staff);
var fee = office.After!.Children.Single(n => n.GetSourcePath() is
    [{ MemberId: nameof(Order.Shipping) }, { MemberId: nameof(ShippingOptions.Cost) }]);
var oldFee = office.GetCounterpart(fee)!;
```

`Flatten` で配送の親を省くと、見出しは「Delivery / Shipping fee」、金額は 1,200.00 → 1,500.50 です。元の位置は `$.Shipping.Cost` です。この例は両側に送料がある注文に限定しています。

## ④ 別のシステムへ金額を渡す

```csharp
var prices = Screens.Prices(comparison.After).ToArray();
var json = JsonSerializer.Serialize(prices);
```

```json
[{"LineId":8,"UnitPrice":25.4},{"LineId":7,"UnitPrice":50}]
```

`Screens.Prices` は `StructureTree.Values` にある元のキーと `decimal` の値を `Price(int LineId, decimal UnitPrice)` に写します。画面で丸めた文字列を数値に戻す処理が要りません。この例は取得済みで金額のある明細を出力します。欠損や null を渡したい場合は、アプリ側の型にも状態を含めます。

## 表示用 API の範囲

| 入力 | `ForDisplay(style)` の戻り値 | 取得できるもの |
|---|---|---|
| `StructureTree` | `StructureDisplayNode?` | 表示する根とその子。表示対象がなければ null |
| `StructureComparison` | `StructureDisplayComparison` | `Before`、`After`、照合済みの相手、変更・非表示・一部表示の件数 |

- 項目には `DisplayPath`、`Name`、`Text`、`IsNull`、`IsEmptyString`、`Children` があり、比較時は `ChangeKind` と表示用の `Status` が使えます。表の横持ち・縦持ちは帳票の出力時に決めます。
- 表示するツリーを一度作ります。元の値と比較結果は共有できます。別のスタイルで表示するときは書式処理を行います。追加・削除した部分の子も作るため、大きな一覧での費用は要検証です。
- 表示を隠しても元の比較結果を変更しません。`GetSourcePath()` は実際のキーを含みます。権限のないデータはアプリ側で渡す前に除きます。HTML に出す文字列はエスケープします。
