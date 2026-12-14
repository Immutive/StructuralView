# 変更だけを自作の画面に表示する

[実行例](Program.cs)　｜　[表示のテスト](../../../tests/RenderContracts/Program.cs)　｜　[検討事項 #15](https://github.com/Immutive/StructuralView/issues/15)

## 顧客と配送担当者に同じ注文を見せる

明細 7 の単価と送料の両方が変わった。顧客の画面では単価だけを見せ、配送担当者には最新の送料を見せたい。

```csharp
var fields = Order.StructureFields;
var unitPrice = fields.Lines.ByKey(7).UnitPrice;
var view = Order.StructureView.Select(fields.Shipping.Cost, unitPrice);
var comparison = view.Compare(OrderCase.Before(), OrderCase.After());

var ja = CultureInfo.GetCultureInfo("ja-JP");
var style = new StructureStyle { UICulture = ja, Culture = ja, PathSeparator = "・" };
var shipping = comparison.Changes.Single(c => c.Path[0].MemberId == "Shipping");
var customer = style with { HiddenPaths = [shipping.Path] };

var display = comparison.Project(customer);
foreach (var row in display.Rows)
{
    if (row.ChangeKind is null) continue;
    Console.WriteLine($"{row.Name}  {row.Before.Text} → {row.After.Text}  {row.Status}");
    Console.WriteLine($"  {row.After.Path}  深さ {row.After.Depth}");
}
foreach (var note in display.Notes) Console.WriteLine(note);
```

```text
明細・7・単価  100 → 50  変更
  $.Lines[7].UnitPrice  深さ 3
非表示の差分は1件です。
```

配送担当者は同じ比較の `comparison.After.Project(englishTree)` で、英語の表示名と金額を取得する。

```text
Shipping fee  1,500.50
元の変更は 2 件
```

- `view.Select(...)` はどの項目を読むかを決める。送料が不要なら、ここで単価だけを選ぶ。送料は評価されず、変更も 1 件だけになる。
- `comparison.Project(style)` は画面に渡す行と注記を作る。非表示の項目は比較結果に残る。元の変更を数えるには `comparison.Changes` を使う。
- ツリーでは `Depth` で字下げし、グループ表では `Group` を見出しに使う。表示上の深さを変えても `Path` で元の位置を区別できる。対応する行がない側の深さと経路は null になる。
- 翻訳後の文字列が同じでも、通常値・空文字列・null・行なしは `Kind` で区別できる。Web 画面に渡す文字列は出力先でエスケープする。

> この例では送料の変更があることが分かっているので、変更から経路を取得している。常に同じ項目を隠す場合は `WithMember`、値の取得を許さない場合は最初の選択で制限する。

## 検証

既存の表示処理から名前、書式付きの値、左右の対応、位置、深さを取り出せれば、アプリ側で比較や翻訳を再実装せずに済む。元の差分や取得回数を変える、表示対象外の値を含む、同名の項目を混同する実装は採用しない。

.NET 10 と 11 で、生成・Reflection・手書きのビューから表示した表を Markdown と HTML の内容と照合した。同名項目の平坦化、表示順、キーの左右別書式、丸めによる表示の一致、追加・削除、非表示の注記、空文字列と null も検証した。通常の出力では自作画面用の行を作らない。

```sh
dotnet run --project eng/spikes/DisplayView -c Release -f net10.0 -- --measure
dotnet run --project tests/RenderContracts -c Release -f net11.0
```

### 使い回すときのメモリ

Linux x64、.NET 10、512 明細の単価をキーで照合。比較の差分を列挙済みの状態で、それぞれ 20 回の準備実行後に 20 回測定した。表は同一スレッドで 1 回あたりに割り当てたバイト数。保持量や実行時間は含まない。

| 変更 | 表示行 | Markdown 作成 | 画面用の全行作成 | 作成済みの各行の金額の文字数を合計 |
|---:|---:|---:|---:|---:|
| 8 | 17 | 36,912 | 36,424 | 0 |
| 512 | 1,025 | 1,771,635 | 1,835,249 | 0 |

元の位置を公開型に変換する処理は、位置を要求するまで待つ。全行分の位置を参照すれば追加の費用がかかる。画面の行は一度に作るため、途中停止や一部の領域だけを表示する用途は別途評価が必要。

## 採否の検討

- この案は単一結果と比較結果に同じ操作を設け、セルと行に加え注記も返す。比較を再実行しない。表示設定は既存の `StructureStyle` を使う。一度作った行を読む限り再書式化もない。
- 行だけの遅延列挙なら呼び出しは短くできるが、すべて非表示で 0 行になったときも通知が必要になる。表示結果と注記を一緒に保持する案を優先する。
- 読み取り前のビューに表示設定を組み込む案では、同じ比較を別の言語で使い回す操作が分かりにくくなる。表示変更だけのために再比較する必要はない。
- 公開候補は 2 メソッドと 5 型。製品化前に型数、行を保持する費用、表示名と構造上の位置を使い分ける操作をレビューする。内部の出力処理には媒体専用の操作が残る。画面側で不要なメソッドを実装しなくて済む形に整理する。
