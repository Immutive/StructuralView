# ツリーのどこに計算項目を加えるか

[#63](https://github.com/Immutive/StructuralView/issues/63) の検討用ブランチです。ここで試す `ExtendAll`、`ExtendShared`、`ExtendRoot` は未採用です。配布済みの機能については [v0.2.0 の利用ガイド](https://github.com/Immutive/StructuralView/blob/v0.2.0/docs/views.md) を参照してください。

[宣言から生成した部品の経路と金額](../TypedQuote/Program.cs) と [住所の共有定義から料金を選ぶ例](../TypedAddress/Program.cs) は、モデルの属性を使います。

```sh
dotnet run --project eng/spikes/TypedQuote -c Release -f net10.0
dotnet run --project eng/spikes/TypedAddress -c Release -f net10.0
```

## 最初に読むサンプル

[住所への追加範囲を比べる](../AddressQuote/Program.cs) と [孫部品の金額を比較する](../PartQuote/Program.cs) は、それぞれモデル定義から出力までを含む独立したプログラムです。試作ブランチのルートから実行できます。

```sh
dotnet run --project eng/spikes/AddressQuote -c Release -f net10.0
dotnet run --project eng/spikes/PartQuote -c Release -f net10.0
```

## 配送先・請求先・登録先に同じ型を使う注文

配送先と請求先には同じ住所定義を渡し、登録先には同じ ID と項目を持つ別の定義を渡します。入力がまだなくても、追加する場所はここで決まります。

```text
Order
├─ Shipping     Address  定義 A
├─ Billing      Address  定義 A
└─ Registered   Address  定義 B
```

次の三つは独立した見積もりです。既存の注文定義は変わりません。

```csharp
int Price(Address a) => a.Zone * 100;
var shipping = orders.GetGroup<Address>("Shipping");
var billing = orders.GetGroup<Address>("Billing");

// すべての住所で使う。配送先、請求先、登録先の 3 か所。
var all = orders.ExtendAll<Address>("quote", b => b.Scalar("Cost", Price));

// 同じ定義を使う住所で使う。配送先と請求先の 2 か所。
var pair = orders.ExtendShared(shipping.Definition, "quote", "Cost", Price, out var cost);

// 配送先だけで使う。注文にある他の値も参照できる。
var one = orders.Extend(shipping, "quote", b => b.Scalar("Cost", o => Price(o.Shipping)));

// どこに追加したかと、今回どの値を使うかは別々に指定する。
var selected = pair.Select(shipping.Get(cost), billing.Get(cost));
```

`cost` はまだどの住所にも結び付いていない追加項目です。`Get` で配置を指定します。登録先や、別の追加で作った同名項目にこの指定を使うと `Select` が拒否します。再起動時は同じ定義を組み立て、`SaveSelection` で保存した指定を `RestoreSelection` で解決します。

[ソース生成を使う場合](../../../tests/StructuralView.AotSmoke/Program.cs)は、追加した項目も生成済みの経路から選択できます。

```csharp
var items = AotReport.StructureFields.Items;
var adjusted = AotReport.StructureSchema.ExtendShared(
    items.Source.Element, "quote", "Cost", x => x.Price * 2, out var cost);
var projected = adjusted.Select(items.ByKey(7).Get(cost));
```

複数の単一値をまとめて追加する場合は、どちらの範囲でも同じ関数を使えます。

```csharp
static void Prices(StructureScalarBuilder<Address> b)
{
    b.Scalar("Cost", a => a.Zone * 100, contract: new(unitId: "JPY", calculationId: "zone-v1"));
    b.Scalar("Tax", a => a.Zone * 10);
}
var all = orders.ExtendAll<Address>("quote", Prices);
var pair = orders.ExtendShared(shipping.Definition, "quote", Prices);
```

## 親・子・孫が同じ部品型の場合

| 何を決めるか | 操作 | 部品 1 → 子 2 → 孫 3・4 に金額を追加した結果 |
|---|---|---|
| すべての部品 | `parts.ExtendAll<Part>(...)` | 100、200、300、600 |
| 特定の部品定義を共有する場所 | `parts.ExtendShared(parts, ...)` | この例は自己参照なので 4 か所。別の部品定義が混じれば対象外 |
| 親だけ。派生した定義を別の注文にも組み込む | `parts.ExtendRoot(b => ...)` | 100。既存の自己参照は元の定義をたどる |
| 親だけ。独立した追加 ID を使う | `parts.Extend("quote", b => ...)` | 100。合成済みの結果を子定義には使えない |
| 孫の階層だけ | `parts.Extend(children.All().Repeat(nested), "quote", b => ...)` | 300、600。金額の計算には各孫が渡る |

```csharp
var children = parts.GetRepeat<Part>("Children");
var nested = children.Element.GetRepeat<Part>("Children");
var quote = parts.ExtendAll("quote", "Cost", (Part p) => p.Quantity * 100, out var cost);
var grandchild = children.ByKey(2).Repeat(nested).ByKey(3);
var selected = quote.Select(grandchild.Get(cost));
var change = selected.Compare(before, after).Changes.Single();
```

孫 3 と 4 の順序を入れ替えても、孫 3 の金額が 300 から 500 に変わったことを検出します。照合のためにキーを取得し、金額は左右 1 回ずつ計算します。生成した定義で保存した指定を手書きと Reflection で復元します。

引数が定義処理だけの既存の `Extend(b => ...)` は、この試作では動作を変えていません。明示的な `RepeatSelf` と生成した自己参照では全階層に伝わり、Reflection で自動構築した子は元の定義を参照します。親だけを意図したコードには `ExtendRoot`、型または共有定義に従うコードには一括追加を使う案です。

## 追加してから選ぶまでの規則

- 型指定は元のツリーの宣言型に一致するオブジェクトを対象にします。実行時の派生型から適用範囲を変えません。値型のグループ `Zone?` は `Zone` で指定します。値がなければ子の計算を呼ばず、選択の結果は `NullAncestor` です。
- 共有指定は定義の実体で判定します。手書きで同じ形を二度作れば別の定義です。Reflection が同じ型に再利用する定義は共通です。対象のグループの `Definition` や繰り返しの `Element` を渡すと、実際に配置した定義を指定できます。
- 明示定義の変換や組み込みは先に済ませます。独立の追加 ID で組み込んだグループには一括追加を伝えません。必要なら、組み込む側の定義を先に変更します。`MapSource` の前後で元の宣言型を指定できます。`Select` は最後です。
- 同じ親の同じ名前、同じ追加 ID の再利用、追加先のない指定、空の一括追加は拒否します。異なる親で同じ名前の単一値を使えます。予約された接頭辞 `auto:s:` は使えません。キーや条件で絞った一部の要素だけに定義を追加することはできません。
- 一括追加の計算規則、単位、比較規則、意味の ID は全配置で共通です。宣言時に `contract` で渡します。一部の配置に別の契約や比較 ID を後付けする指定は拒否します。計算内容の変更はアプリ側で規則 ID に反映します。
- 定義の保存では、一つの宣言に複数の配置が結び付きます。型の全配置から共有する配置だけに変更したら、外れた配置を報告します。定義の差分と保存した選択の復元は別々に検査します。保存形式のバージョンはこの試作で変更していません。

## 実装の判断材料

[一括追加](../../../src/StructuralView/Definitions.Additions.cs)は定義の構築時に対象を解決します。既存の変換を再適用するとき、利用側の定義処理を再実行しません。再帰する定義は有限の参照で保持します。評価の途中でツリーを展開して追加先を探す処理はありません。

[選択の実装](../../../src/StructuralView/Engine/CatalogPlan.cs)は、グループの連続した経路をループでたどります。同じメンバー配置から選ぶ場合、並びと参照先だけを再利用します。入力や条件の結果は評価ごとに分離します。値や差分を複数の中間オブジェクトに複製する処理も減らしました。

個別の配置を指定した最初の合成では、[評価に使う経路](../../../src/StructuralView/Engine/CatalogDefinition.cs)を親からたどって組み立てます。グループに直接追加した値だけを選ぶ場合は、[その経路に選んだ項目を接続](../../../src/StructuralView/Engine/CatalogMountedSelection.cs)します。別の入力型を使う場合、複数の合成元をまたぐ場合、元の項目と混ぜて選ぶ場合などは通常の選択処理を使います。

既定の比較を使う一部のキーは型を保ったまま索引に保存し、必要になった位置だけキーを経路に変換します。連続する整数では元の配列順も使います。独自の比較関数では既存の呼び出し順を保ちます。選択を 1 件に絞っても、重複判定に必要なキーは読みます。最初の項目を一つだけ保持できるキャッシュは、別の項目が必要になった時点で配列に切り替えます。全項目を読むときは切り替えの処理が増えます。

## 再現手順

リポジトリのルートから実行します。

```sh
dotnet build eng/spikes/ExtensionScopes -c Release -warnaserror
dotnet run --project eng/spikes/ExtensionScopes -c Release -f net10.0 --no-build
dotnet run --project eng/spikes/ExtensionScopes -c Release -f net11.0 --no-build
python3 eng/verify.py
python3 eng/verify.py --aot
```

| 確認する例 | 検査内容 |
|---|---|
| [注文・部品・相互再帰](Program.cs) | 3・2・1 か所の区別、親だけの再利用、元の定義の不変性、孫の並べ替え、選択の復元、Reflection による相互再帰 |
| [合成の境界](Boundaries.cs) | 値型のグループ、入力変換、追加先の制限、複数項目、別の名前空間への誤復元の拒否 |
| [契約と配置](Metadata.cs) | 規則変更、一括追加の範囲の変更、独立した追加との名前の衝突 |
| [評価の境界](ScopeRegressions.cs) | 兄弟の取得、再入、例外の再利用、重複キーと失敗の順序、孫 256 件の並行比較 |
| [Native AOT](../../../tests/StructuralView.AotSmoke/Program.cs) | 生成したグループや要素から追加項目を選び、保存・復元・比較する |

[計測用コード](Measurements.cs)はこのブランチ単体で動きます。他のビルドやテストが終わってから実行します。

```sh
dotnet run --project eng/spikes/ExtensionScopes -c Release -f net10.0 --no-build -- --measure
dotnet run --project eng/spikes/ExtensionScopes -c Release -f net11.0 --no-build -- --measure
```

各操作の戻り値、計算回数、キー取得回数を確認してから、ウォームアップ後の 13 サンプルの中央値を出します。`extend` は追加だけ、`read` は選択済みの金額の合計、`changes` は変更件数、`delta` は変更額の合計です。単位は 1 操作あたりの µs と、実行スレッドで割り当てたバイト数です。`shipping/cold` と `grandchildren/cold` は、それぞれ最初からある定義と配置の指定を使い、個別追加、選択の準備、1 件の初回取得を毎回行います。プロセスの起動時間や使用後の保持量は含みません。

孫 256 件のうち 16 件の金額を変え、うち 1 件だけの選択と全件の選択を比べます。子 2 件と選んだ子の孫 256 件のキーを取得します。`sparse` では孫のキーを 37 刻みにします。比較は左右の入力を使うのでキー 516 回、金額は 2 回または 512 回です。

## 採用を判断する際の注意点

- 追加範囲を操作名から読み取れます。反面、親だけを追加する操作と、独立した追加 ID を持つ既存の操作の使い分けが必要です。既存の自己参照の既定動作を統一する場合は、どのコードの結果が変わるか別途決める必要があります。
- 一括追加の対象は単一値です。グループや繰り返しを丸ごと加える場合は、既存の配置指定や、配置前に再利用する定義を組み立てる方法があります。
- 今回の速度の検証は手書きの注文と部品の定義に限定しています。生成、Reflection、Native AOT は結果の検査を行います。相互再帰する定義の自動生成や、循環している入力の走査は今回の対象外です。
- 製品化する場合は、評価の変更、追加の API と保存、生成コードの対応に分けてレビューします。採用版の原則を `docs/design.md` に反映し、実行例を継続して検査する予定です。
