# 注文の変更を独自の画面に表示する（#15 の試作）

顧客には明細 7 の単価を見せ、社内向けに送料も確認する。同じ比較結果から両方を作る。[実行例](Program.cs) の `ForDisplay` は採否を検討中の API。

```csharp
var ja = CultureInfo.GetCultureInfo("ja-JP");
var f = Order.StructureFields;
var schema = Order.StructureSchema.Select(f.Shipping.Cost, f.Lines.ByKey(7).UnitPrice);
var comparison = schema.Compare(before, after);
var style = new StructureStyle { UICulture = ja, Culture = ja, NumberFormat = "N2", PathSeparator = "・" }
    .WithMember<Order>("Lines", new StructureItemStyle().WithKeyFormat<int>((id, _) => $"L{id}"))
    .WithMember<Order>("Shipping", new() { Hidden = true });

var screen = comparison.ForDisplay(style);
if (screen.After is { } root) Draw(root, 0);
Console.WriteLine($"変更 {screen.ChangeCount} 件、うち非表示 {screen.HiddenChangeCount} 件");

void Draw(StructureDisplayNode node, int depth)
{
    var value = node.Kind == StructureNodeKind.Group ? ""
        : $"  {screen.GetCounterpart(node)?.Text} → {node.Text}  {node.Status}";
    Console.WriteLine(new string(' ', depth * 2) + node.Name + value);
    foreach (var child in node.Children) Draw(child, depth + 1);
}
```

```text
ルート
  明細
    L7
      単価  100.00 → 50.00  変更
変更 2 件、うち非表示 1 件
```

単一表示は `comparison.After.ForDisplay(style)` からたどる。比較では `screen.Before` と `screen.After` がそれぞれの順序を保つ。削除は変更前、追加は変更後だけに現れる。両側にある項目は元の照合結果で結び付く。明細の表示名をすべて「商品」にして並べ替えても、`GetCounterpart` は同じキーの相手を返した。

## どの API が必要か

| 用途 | 呼び方 | 選ぶ理由 |
| --- | --- | --- |
| 生の値から自前で描画 | `foreach (var n in comparison.After.Root.Children) DrawRaw(n);` | 現行 API で必要な枝だけを読める。送料も取得できるため、画面側で非表示・整列・書式を実装する必要がある。 |
| 画面やメールに帳票を埋め込む | `comparison.RenderHtml(style)`、`comparison.RenderMarkdown(style)` | 現行 API でツリー、縦持ち、横持ち、グループ表に切り替えられる。 |
| 独自のツリー部品で項目を選ぶ | `comparison.ForDisplay(style)` | 表示専用の 2 型を追加する案。表示済みの名前・値・子を何度も使える。初回に両側の表示対象をすべて確定する。 |

**提案**　独自の画面にも帳票と同じ表示規則が必要なら、3 番目を追加する。表の配置は引き続き帳票出力が担う。試作の `ForDisplay` は `Layout` にかかわらずツリーを返す。

## 実行例で確認したこと

- 送料を非表示にしても元の差分は 2 件。選択外の取得は 0 回、単価と非表示の送料は左右で各 1 回、単価の比較は 1 回。画面・Markdown・HTML で取得済みの値を共有した。単価の書式関数は出力ごとに 2 回、非表示の翻訳と書式は 0 回。
- 3 出力で「明細・L7・単価」と書式を確認。左右が同じ表示値でも変更を維持した。英語では配送を平坦化し、`Delivery / Shipping fee` と `1,500.50` を表示。元の経路は `$.Shipping.Cost` のまま。
- [試作コード](../../../src/StructuralView/StructureDisplayTree.cs) は帳票と同じ表示変換、名前・キーの解決、値の書式、判定、非表示件数の集計を使う。追加・削除した部分木は先頭の項目まで表示する。

### 作成と再利用のコスト

```sh
dotnet run --project eng/spikes/DisplayTree -c Release -f net10.0 -- --measure
dotnet run --project eng/spikes/DisplayTree -c Release -f net11.0 -- --measure
```

512 明細の単価だけを比較し、変更を全件取得した後の 1 回あたりの割り当て量。10 回の予備実行後、同じスレッドで 20 回の平均を取った。再走査では作成済みの左右の表示文字列の長さを合計した。

| .NET | 変更 | Markdown 作成 | 表示ツリー作成 | 再走査 |
| --- | ---: | ---: | ---: | ---: |
| 10.0.16 | 8 件 | 40,792 B | 46,360 B | 0 B |
| 10.0.16 | 512 件 | 1,979,446 B | 2,362,104 B | 0 B |
| 11.0.1 | 8 件 | 40,720 B | 46,328 B | 0 B |
| 11.0.1 | 512 件 | 2,001,017 B | 2,362,153 B | 0 B |

## 画面に渡す情報

- `node.GetSourcePath()` で表示中の項目から元のキーを参照できる。キーを「商品」と表示した場合も明細 7 を識別できた。これをメソッドにすると、標準設定の System.Text.Json でノードを保存したときに元の経路は含まれない。
- `node.IsNull` と `node.IsEmptyString` で、同じ書式関数を使っても null と空文字を判別できた。値のない側は `GetCounterpart` が null になる。非表示になった側も相手が見つからないことがある。
- 表示文字列はプレーンテキスト。HTML に埋め込むときは画面側でエスケープする。元の経路は明示的に取得でき、キーが表示名にも含まれうる。非表示はアクセス制御には使えない。

深いツリーでは各項目に表示経路全体を持つ費用が増える。巨大なツリーの一部だけを開く用途と保持メモリは未検証。
