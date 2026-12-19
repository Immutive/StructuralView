# 元の値を保って編集し、保存前に検証する

[English](editing.md) ・ [ガイド一覧](README.ja.md)

**開発版**　[2 つの値を比較する](quick-start.ja.md)には、変更前と変更後が必要です。では、利用者がまだ入力している途中ならどうでしょう。入力欄を空にしたり、範囲外の数を入力したりしても、保存済みのオブジェクトは有効なままにしておきたいところです。

## 最初の変更を確かめる

[Playground で下書きを開く](https://immutive.github.io/StructuralView/ja/playground/?edit=draft)。荷物 7 は単価 5、数量 1 です。保存済みの列を見ながら操作してください。

| 操作 | 下書きで起きること | 保存済みの小計 |
|---|---|---|
| 数量と単価を各 1 増やす | 単価 6 × 数量 2 で小計 12。2 項目に差分が出る | 5 |
| 数量を 0 にして Tab を押す | 整数には変換できるが、1～999 の規則に反して保存できない | 5 |
| 数量を 2 に直してメモリに保存する | 保存先が返した値が次の比較基準になり、差分が消える | 12 |

再読み込みすると最初の例に戻ります。上部の左矢印は直前の操作を取り消し、右矢印はその操作をやり直します。最初の一括変更は 1 操作です。生成フォームで項目の横にある丸い矢印は、その項目だけを保存値に戻します。

## 同じキーを編集と比較に使う

[モデル](../examples/EditingDomain/Shipment.cs)に `GenerateStructureSchema` と `GenerateStructureEdits` を付けます。次は [Blazor 画面](../site/Playground/EditingDemo.razor)の操作を C# で再現する抜粋です。配布版 v0.4.0 には編集機能がないため、手元で同じモデルの動作を検査するには main のリポジトリで次のコマンドを実行します。画面の起動方法は[サイトのビルド手順](../site/README.ja.md)を参照してください。

```shell
dotnet run --project tests/EditingContracts -c Release -f net10.0
```

```csharp
ShipmentEditSession edit = Shipment.StructureSchema.BeginEdit(shipment);
edit.EnableHistory(20);
edit.Batch(fields =>
{
    var row = fields.Parcels.ByKey(7);
    row.Quantity.Set(2);
    row.Price.Set(6m);
});
```

`ShipmentEditSession` は自動生成される型です。ローカル変数なら `var` も使えます。Blazor で画面に編集状態を管理させる場合は `<StructureEditor Schema="@Shipment.StructureSchema.Editor()" Value="@shipment" OnCommit="@Save" />` と書けます。どちらも宣言した規則を既定で検証します。従来、属性を付けたまま検証を行わなかったコードは `BeginEdit(shipment, validation: false)` を明示してください。

**同じ違反を日英で表示する**　[配送モデル](../examples/EditingDomain/Shipment.cs)の型に `[StructureDisplayResource(typeof(ShipmentText))]` を指定します。全モデルの既定値には `[assembly: StructureDisplayResource(typeof(ShipmentText))]` を使い、例外だけ型に指定します。[既定言語](../examples/EditingDomain/ShipmentText.resx)と[日本語](../examples/EditingDomain/ShipmentText.ja.resx)のキーをそろえます。

| 対象 | リソースキー | 日本語の例 |
|---|---|---|
| 項目名 | `Parcel_Quantity` | 数量 |
| 単項目の属性 | `Parcel_Quantity_Range` | {0}は{1}～{2}の範囲で指定してください。 |
| 項目間のエラー・警告 | `DeliveryWindow_InvalidRange` | 終了は開始より後に指定してください |

`Range` の引数は項目名、下限、上限の順です。規則には `Code`（省略時はメソッド名）を使います。表示名のキーは `KeyPattern` や `StructureDisplayResourceKey` で変更できます。検証文言は型名・メンバー名・属性名（Attribute を除く）または型名・コードで検索します。DataAnnotations の明示的なリソース指定を優先します。該当する翻訳がなければ `Message` を表示します。

```csharp
edit.Fields.Window.Start.Set(30); // End = 20
var issue = edit.Validation!.Issues.Single();
var ja = CultureInfo.GetCultureInfo("ja-JP");
var en = CultureInfo.GetCultureInfo("en-US");
Console.WriteLine(issue.GetMessage(ja));
Console.WriteLine(issue.GetMessage(en));
```

`GetMessage` は検証を再実行しません。項目別の `EditProblem` でも同じ操作ができます。[フォーム](https://immutive.github.io/StructuralView/ja/playground/?edit=form)で終了を 10 にして言語を切り替えてください。Blazor は `Language`、WPF と WinForms は各ビューに渡したカルチャを使います。

`ByKey(7)` は位置が変わっても同じ荷物を選びます。変更をまとめた単位と、比較する項目の数は別です。次の例では履歴が 1 操作、差分が 2 件です。小計は計算結果なので比較対象から外します。

```csharp
if (!edit.HasInvalidInput && edit.Problems.Count == 0 &&
    edit.TryBuild(out var candidate, out _))
{
    var row = Shipment.StructureFields.Parcels.ByKey(7);
    var view = Shipment.StructureSchema.Select(row.Quantity, row.Price);
    var changes = view.Compare(edit.Original, candidate).Changes;
    Console.WriteLine(changes.Count());
}
```

## 保存を止める条件を決める

- **入力形式**　数量に `-` と入れると、入力文字列と直前の数値を別に保持します。数値に変換できない間は `HasInvalidInput` が true です。
- **業務規則**　数量の範囲はモデルの `Range` 属性で指定します。複数項目にまたがる規則は[開始と終了の例](https://immutive.github.io/StructuralView/ja/playground/?case=50&value=33)で確認できます。[編集中と構築後の検証](design.ja.md#時間範囲を検証する)も参照してください。
- **外部の状態**　在庫や他の利用者の更新は、アプリが確認します。`TryBuild` が成功しても保存が許可されたとは限りません。[保存処理](design.ja.md#不変の出荷データを編集する)は `CommitAsync` に渡します。保存先が受理したモデルを返したときに基準が更新されます。

## 入力や表示を変える

| 試す操作 | 確認する結果 | C# と設計 |
|---|---|---|
| [入力部品を替える](https://immutive.github.io/StructuralView/ja/playground/?edit=form) | 単価に `1e-` と入力し、言語や部品を替えても入力途中の文字列が残る | [生成フォーム](design.ja.md#blazor-で編集画面を生成する) |
| [表から詳細を開く](https://immutive.github.io/StructuralView/ja/playground/?edit=address) | Tokyo · HQ の階を 2 から 4 にすると、要約が同じでも変更が 1 件残る | [グループ列](design.ja.md#グループ列から詳細を開く) |
| [比較基準を替える](https://immutive.github.io/StructuralView/ja/playground/?edit=compare) | 単価を 8 にして標準テンプレートと比べると差分が消える。保存値 5 との違いは残る | [比較処理](../site/Playground/ComparisonDemo.razor.cs) |
| [在庫を確認する](https://immutive.github.io/StructuralView/ja/playground/?edit=draft) | 在庫確認を有効にすると数量 12 は在庫不足、7 は保存可能。外部更新を再現すると保存が止まる | [非同期の検査](../site/Playground/EditingDemo.razor) |
| [保険と配送種別を変更する](https://immutive.github.io/StructuralView/ja/playground/?edit=options) | 変更確認で 2 項目を見比べられる | [画面の定義](../site/Playground/GeneratedEditorDemo.razor) |

## 複数の行を扱う

| 試す操作 | 確認する結果 | C# と設計 |
|---|---|---|
| [表に貼り付ける](https://immutive.github.io/StructuralView/ja/playground/?edit=grid) | 見本をコピーして Pen の単価に貼り付けると合計が 16 から 22 に変わる。初期状態で単価 8 と手数料 2 を同時に貼ると両方とも変わらない | [権限と一括更新](design.ja.md#抽出した表を編集する) |
| [1 万行を絞り込む](https://immutive.github.io/StructuralView/ja/playground/?edit=large) | 単価 5001 以上を降順で表示し、先頭の単価を 31 に変更する。表から消えた荷物 10000 の数量を 1 増やすと小計は 62 になる | [行の追跡](design.ja.md#抽出した行を複数の画面で使う) |
| [重複したコードを探す](https://immutive.github.io/StructuralView/ja/playground/?edit=virtual) | コード変更を許可し、先頭を P00002 にすると 2 行にエラーが出る。Box に直すと両方消える | [画面外の行](design.ja.md#画面外の行を編集する) |

## Windows で同じデータを共有する

ビルドせずに試すには、[Windows Playground の実行一覧](https://github.com/Immutive/StructuralView/actions/workflows/desktop-playground.yml?query=branch%3Amain)で main の成功した実行を開きます。GitHub にサインインして Artifacts から `StructuralView-DesktopPlayground-win-x64` をダウンロードし、ZIP をすべて展開して `DesktopPlayground.exe` を起動してください。Windows x64 用の .NET ランタイムを同梱しています。左右の画面で同じデータを編集でき、保存先はアプリのメモリです。検証したコミットは `BUILD.txt` で確認できます。保持期間は14日です。期限切れの場合は書き込み権限のある人が Run workflow で main を選び、再作成できます。

[Windows Playground](../examples/DesktopPlayground/Program.cs) は出荷データの単価 5 を WinForms で 12 に変更し、WPF で 5 に戻します。プログラムから 9 に変更して保存すると、次の取消では 9 に戻ります。Windows で次のコマンドを実行します。自動検査には末尾に ` -- --check` を付けます。

```shell
dotnet run --project examples/DesktopPlayground -c Release
```

Windows の検査では、荷物 1 万件から 50 件を抽出します。別タブで最後の荷物の単価を 1 にすると両方の表から外れますが、WPF のスライダーは同じ荷物を編集できます。ネストした商品には両環境のフォームを使い、同じ商品番号 7 を倉庫と商品のキーで区別します。

同じ例で単価と数量を 2 行分選択します。WPF から 12 と 3、8 と 4 を貼り付けると、WinForms の先頭行の金額は 36 になります。最後の 4 を x に変えて貼り付けると、どのセルも更新されません。[Windows の表で範囲を編集する](design.ja.md#windows-の表で範囲を編集する)
