# 項目の移動後も保存した選択を復元する

[English](stable-ids.md) ・ [ガイド一覧](README.ja.md)

見積もりでは「配送の送料」、請求書では「費用の配送料」を使います。同じスキーマ ID のもとで、両方の項目に同じ固定 ID を付けると、利用者が見積もりで選んだ送料を請求書でも開けます。金額と入力上の位置は現在の定義から読みます。

## 保存から復元まで

[パッケージを追加したコンソールアプリ](package-usage.ja.md) の `Program.cs` を以下で置き換えます。変更前と変更後で別々の型を使い、同じアプリ内で再起動前後の定義を作ります。

```csharp
using System;
using System.Linq;
using Immutive.StructuralView;

var before = ShippingEstimate.StructureSchema
    .WithFieldId(ShippingEstimate.StructureFields.Delivery.Fee, "delivery-fee");
var selection = before.Select(ShippingEstimate.StructureFields.Delivery.Fee).SaveSelection();
var definition = before.ExportStructure(type => type.Name).ToJson();

var after = ShippingInvoice.StructureSchema
    .WithFieldId(ShippingInvoice.StructureFields.Charges.ShippingFee, "delivery-fee");
// Check the new parent before restoring. An ID alone cannot establish meaning.
// 同じ ID でも別の項目に変わり得るため、復元前に移動先を確かめる。
var previous = StructureDefinitionSnapshot.FromJson(definition);
var changes = previous.Compare(after.ExportStructure(type => type.Name));
var fee = changes.Single(change => change.FieldId == "delivery-fee");
if (fee is not { Kind: StructureDefinitionChangeKind.Modified,
    Before.ParentId: "auto:m:Delivery", After.ParentId: "auto:m:Charges" })
    throw new InvalidOperationException("予定していた送料の移動を確認できません。");

var selected = after.RestoreSelection(selection);
var invoice = new ShippingInvoice(new Charges(900m));
var value = selected.Read(invoice).Values.Single();
Console.WriteLine(value.Value); // 900

[GenerateStructureSchema("shipping")]
internal sealed partial record ShippingEstimate(Delivery Delivery);

[GenerateStructureSchema("shipping")]
internal sealed partial record ShippingInvoice(Charges Charges);

internal sealed record Delivery(decimal Fee);
internal sealed record Charges(decimal ShippingFee);
```

| 操作 | 結果 |
|---|---|
| 定義の比較 | `delivery-fee` の親が `Delivery` から `Charges` に移り、この項目の定義に `Modified` が 1 件出ます。親グループの削除と追加は別に報告されます。 |
| 選択の復元 | 同じ項目 ID で `Charges.ShippingFee` を参照できます。 |
| 請求書 1 件の読み取り | `900` と表示します。入力は一つなので金額の変更件数は求めていません。 |

同じ ID でも意味は変わり得ます。型、単位、計算規則などの変更を許容できるかは、アプリ側で[定義の差分を確認](restart.ja.md)してください。例では使う型が少ないため `type.Name` を使いました。実際には異なる型に同じ ID を付けないようにしてください。

## どの識別子を決めるか

| 目的 | 指定 | 送料の例 |
|---|---|---|
| 同じ親の下でメンバーを識別する | `MemberId`。生成と Reflection では `StructureSchemaMemberId` 属性、手書きでは登録時の名前 | `Fee` から `ShippingFee` に変更 |
| 定義の比較と保存した選択で一つの項目を識別する | `SchemaId` と項目の `Id`。既定は経路から決まり、`WithFieldId` で指定できる | `shipping` と `delivery-fee` を維持 |
| 業務上の意味を記録する | `StructureFieldContract.MeaningId`。複数の項目が同じ意味を持てる | 同じ意味の候補を調べる場合は[移行の例](../tests/SelectionContracts/MovingField.cs)を参照 |

`WithFieldId` は新しい定義を返します。元のハンドルも引き続き選択に使えます。新しい ID は派生先の `TryGetField("shipping", "delivery-fee", out var field)` などで確認できます。以前の自動 ID の別名は残りません。既に選択を保存した利用者がいる場合は、以前の `StructureFieldInfo.Id` を移動先の固定 ID に指定する方法もあります。

例えば旧版で固定 ID を付けずに `Delivery.Fee` を保存した場合、新しい固定 ID `delivery-fee` だけでは復元できません。[`MoveFee` の移行例](../tests/SelectionContracts/StableIds.cs)では、保存時の ID `auto:m:Delivery/m:Fee` を移動先でそのまま指定しています。廃止した ID を別の用途に割り当てると、旧設定が別の項目を選んでしまうので、[更新時に ID の再利用を確認](restart.ja.md#更新時に規則と項目-id-を点検する)してください。

## 繰り返しと合成での注意

- 単一値のほか、グループと繰り返しにもそれぞれ固定 ID を付けられます。生成されたグループや繰り返しは `Source` から型付きハンドルを取得します。親の ID を固定しても、子の自動 ID は従来どおり経路で決まります。
- 繰り返しの中にある項目に ID を付けるときは、外側から順に `All()` を使います。[`CheckGeneratedRepeat`](../tests/SelectionContracts/StableIds.cs) では、`WithFieldId(lines.All().UnitPrice, "net-price")` で全明細に共通する単価の定義を指定しています。保存時には `ByKey(7)` などで個別の要素を選べます。繰り返し自体の経路も変わる場合は、その繰り返しの ID も維持します。[要素の照合規則](keys.ja.md)の変更や別の繰り返しへの移動、保存したキーの型の変更は復元時に拒否されます。
- 同じスキーマの全配置で一意の ID を指定します。共有・再帰により一つの宣言が複数の位置に現れる場合には固定できません。明細が何件あっても、明細の定義が一つならその中の送料を固定できます。
- `MapSource` や独立した ID での合成、`Select` より先に、各モデルの定義で ID を指定します。別のスキーマ ID を持つ計算モデルには同じ項目 ID を付けられます。辞書のキーや要素そのものには名前付きメンバーがないため、直接の固定はできません。

[実行可能なテスト](../tests/SelectionContracts/StableIds.cs)では、生成・手書き・Reflection 間の復元、別のスキーマとの合成、キー付きの明細、元の定義と表示・比較規則の保持を確認できます。

```sh
dotnet run --project tests/SelectionContracts -c Release -f net10.0
```

アプリを更新する場合は[保存形式の版とキーの照合規則](compatibility.ja.md)も確認します。
