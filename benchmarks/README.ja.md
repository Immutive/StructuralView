# 比較と表示の性能を測る

[English](README.md) ・ [ガイド一覧](../docs/README.ja.md) ・ [プロジェクトの概要](../docs/overview.ja.md)

標準の検査では明細 512 件の注文を使い、変更を一度だけ数える費用、変更を見つけて止まる費用、詳細を保持して繰り返し使う費用を測ります。入力の作成と正しさの検査は計時から外します。表示では同じ比較結果を使い、言語や数値書式を切り替えます。

**最初に測定対象を確認します。** このページで最新の競合測定は `0.4.0-alpha.1`（52884938f6e1）です。配布した v0.4.0 そのものの競合測定値はこの表にありません。

| 知りたいこと | 測定する操作 |
|---|---|
| 変更があるか | `HasChanges` で最初の変更を見つけたら止める |
| 変更は何件か | `VisitChanges` で全件を数える場合と `Changes` の列挙で数える場合を比べる |
| 詳細を何度も開くとどうなるか | 結果を初めて作る処理と、同じ結果を再利用する処理を分けて測る |

`B/op` は 1 操作で割り当てたバイト数です。画面で結果を保持する場合は、その間に参照が残るオブジェクトのメモリ量も別に測ります。

初めて測るときは[再現手順](#再現手順)から始めてください。1 回の走査で集計するなら [`VisitChanges` と `Changes.Count()`](#基準と測定範囲)、同じ結果を複数画面で使うなら[表示用ツリーの再利用](#表示用ツリーを使い回す費用)が目安になります。[実行オプションの一覧](StructuralView.Benchmarks/Program.cs)も参照できます。

## 他の実装との比較

[競合比較の手順と機能表](Competitors/README.ja.md)に、差分ライブラリで単価を比べる例と、マッピング・辞書・JSON・XML で計算した金額を比べる例があります。リリース候補の確認時や大きな変更の後に手動で測定し、結果をこの節からたどれるようにします。

| 測定開始（UTC） | 対象 | 比較表 | データ |
|---|---|---|---|
| 2026-12-17 23:34 | 0.4.0-alpha.1（52884938f6e1） | [v0.4.0 配布前の選択・比較規則と計算項目](Competitors/results/2026-12-17T233433Z-52884938f6e1/README.md) | [全条件の数値](Competitors/results/2026-12-17T233433Z-52884938f6e1/measurements.tsv) |
| 2026-12-16 23:37 | 0.3.0-alpha.1（5d423145fb45） | [欠番のある明細の照合を変更した後](Competitors/results/2026-12-16T233718Z-5d423145fb45/README.md) | [全条件の数値](Competitors/results/2026-12-16T233718Z-5d423145fb45/measurements.tsv) |
| 2026-12-16 22:51 | 0.3.0-alpha.1（bb22518c0c76） | [差分・計算項目・通知の違い](Competitors/results/2026-12-16T225112Z-bb22518c0c76/README.md) | [全条件の数値](Competitors/results/2026-12-16T225112Z-bb22518c0c76/measurements.tsv) |

**次の 2 段落は過去の測定例です。** [0.3.0-alpha.1、5d423145fb45](Competitors/results/2026-12-16T233718Z-5d423145fb45/README.md)、Linux x64、Xeon Platinum 8573C、SDK 11.0.101、.NET 10.0.16 と 11.0.1 を使いました。同じランタイム、同じ操作で比べてください。

5d423145fb45 では、1,024 明細のうち 103 件の単価変更をすべて取得する操作で、生成した StructuralView の時間が .NET 10 で 200 µs、.NET 11 で 246 µs でした。同じ入力で測定した外部 3 製品はそれぞれ 516〜4,394 µs、513〜4,606 µs です。各製品が保持する付加情報は異なります。件数だけが必要なら、`VisitChanges` で 73〜74 µs でした。

1,024 件の金額を計算して末尾だけの変更を取り出す場合は、左右で ID の集合が同じと仮定する専用の辞書処理が約 12 µs、StructuralView が 128〜159 µs でした。StructuralView では変更が 0 件、末尾だけ、全件のいずれでも前回から 44,384 B ずつ割り当てが減りました。

<a id="id-に欠番がある明細を照合する"></a>

## ID に欠番がある要素を照合する

[変更前後の計測結果と再現手順](results/2026-12-16-keys-5d423145fb45/README.md)では、連番、規則的な欠番、不規則な欠番、昇順以外、逆順の 5 通りを測定しました。[この測定](StructuralView.Benchmarks/KeyedAmounts.cs)では、欠番を含む整数 ID が左右で同じ昇順に並ぶとき、1,024 明細の金額を比較する際の割り当て量が約 60% 減りました。通常の性能検査とは別に、リポジトリのルートから次のコマンドで実行できます。

```sh
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --keys
```

## 再現手順

[global.json](../global.json) が指定する SDK と .NET 10 ランタイムを用意し、リポジトリのルートで実行します。本体と生成器は同じソースツリーからビルドします。性能測定専用のパッケージは不要です。

```sh
dotnet --info
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release --no-build -- --verify
```

既定では .NET 10 が対象です。以下の `net11.0` のコマンドも試す場合は .NET 11 ランタイムも用意します。標準出力を保存すると、`#` で始まる環境や判定の行を除いて TSV として読めます。実行時間を追うときは、同じランナーでほかの負荷を避けて複数回実行し、SDK、ランタイム、CPU、GC 設定も記録してください。

<a id="単価を金額と税額で共有する費用"></a>

## 一度取得した値を複数の計算で使う費用

[計算方法ごとの測定手順](price-sharing.ja.md) では、項目ごとの単価取得、全件を変換するアプリの `Lazy`、選択した明細を変換する型付き `Extend` を比較します。

<a id="明細-1-万件の配列を走査する費用"></a>

## 要素 1 万件の配列を走査する費用

[明細を位置で照合する例](StructuralView.Benchmarks/ArrayVisitors.cs) では、同じ配列に手書きの定義（`defined`）と生成した定義（`generated`）を適用します。インデックスを 0 から始まる i とし、各明細は ID が i、単価が i + 0.5、重量が 2 × i です。変更時は単価だけを 1 増やします。比較用の明細と配列は同値の場合も左右で別々に作ります。

この例では `VisitValues` と `VisitChanges` が、配列をたどる前に各項目の型と取得関数を一度だけ確定します。対象は、位置で照合し、要素の直下に単一値が 1～4 個だけあり、既定の比較を使い、取得順と比較順が同じ場合です。4 個は JIT が生成する処理の大きさを抑えるための内部上限です。スキーマには何個でも項目を置けます。

途中の要素が null なら、その位置から通常のツリー走査を続けます。キー照合、項目の一部だけを選んだ比較、循環の検査が必要な場合や Native AOT でも通常の走査を使います。[停止・例外・通知順の検査](../tests/SelectionContracts/ArrayVisits.cs) は一回の走査を対象にしています。取得結果を再利用する `Read` と `Compare` は従来どおりツリーで値や差分を共有します。

```sh
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net10.0/StructuralView.Benchmarks.dll --array
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror -p:BenchmarkFramework=net11.0
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net11.0/StructuralView.Benchmarks.dll --array
```

| 操作 | 検査する結果 |
|---|---|
| `array/values` | 30,000 値の合計 199,985,000 |
| `array/values-first` | 先頭の ID 0 を受け取って停止 |
| `array/changes` | インデックスが 10 の倍数の 1,000 件が変更、差の合計 1,000 |
| `array/equal` | 同値の全要素を調べて差分 0 件 |
| `array/changes-first` | `array/changes` の最初の変更で停止、差は 1 |
| `array/changes-last` | 末尾だけを変更し、最初の変更で停止、差は 1 |

構造体の Visitor を `ref` で渡し、件数、合計、完了と停止を検査します。`array/startup` は別プロセスで定義の初回取得から `array/changes` の完了までを 3 回測ります。入力の作成は計測外です。ほかの行は定義を再利用し、予熱後に順番を入れ替えて 7 組測ります。配列の走査では 1 標本が約 20 ms 以上になるまで反復数を増やします（最大 16,384 回）。

`time_ratio` と `alloc_ratio` の基準はその回の `defined` です。別コミットと比べるときは同じ環境で `generated` の中央値（µs）、割り当て量（B/回）、`OrderBatch` の生成ソース量を比較してください。この計測は `--verify` の対象外です。

<a id="不変の注文をそのまま比較する費用"></a>

## 同じ不変の入力を比較する費用

[同一参照の測定](StructuralView.Benchmarks/SnapshotComparison.cs)では 4,096 件の明細を持つ同じ注文を左右に渡す場合（`same`）と、別々に作った注文の先頭（`first`）または末尾（`last`）の単価だけが変わる場合を比べます。

```sh
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net10.0/StructuralView.Benchmarks.dll --identity
dotnet build benchmarks/StructuralView.Benchmarks -c Release -warnaserror -p:BenchmarkFramework=net11.0
dotnet benchmarks/StructuralView.Benchmarks/bin/Release/net11.0/StructuralView.Benchmarks.dll --identity
```

全体（`full`）、全明細の単価（`all`）、先頭のキー 7 の単価（`one`）、単価が 1200.5 以上の明細（`where`）で毎回 `Compare` を作り、変更件数を数えます。条件付きの先頭は変更後だけが条件を満たします。キー 7 だけの選択では末尾の変更を含みません。

`all/reuse` は取得済みの同一ツリーを毎回 `CompareTrees` の両側に渡します。`all/read-once` は毎回一度だけ `Read` し、その結果を両側に渡します。計時に定義の構築、左右の詳細の表示、入力の保持期間の検査は含めません。片側だけを残したときの入力の寿命は[弱参照を使って別に検査します](../tests/ChangeReuse/SnapshotSharing.cs)。

## 生成・固定 ID・状態型を使う場合の費用

```sh
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --definitions
```

[在庫の測定](StructuralView.Benchmarks/Definitions.cs)では同じ座標、配送オプション、部品を選び、生成・Reflection・固定 ID を付けた生成定義で変更 3 件を確かめます。`compare` は入力から比較し、`compare-trees` は取得済みの二つのツリーから毎回新しく比較します。初回の定義構築と選択の費用は含みません。

`check-translations` は入力を読まずに翻訳の不足を検査します。この例では明示的な翻訳キーがなく、定義をたどる分を測ります。価格の `scalar` と `variant` は同じ独自型を使い、通常値の取り出し方だけを後者に登録します。各時間は 7 標本の中央値です。一括計算と単独の追加は[別の測定](../docs/bulk-pricing.ja.md)で比較できます。

## 保存した画面を開く費用

300 件の注文明細から 1・16・128 件の単価をキーで選びます。保存した順に単価を読み直せることを確認してから、[各操作を計測します](StructuralView.Benchmarks/Restore.cs)。

```sh
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --restore
```

`select` は準備済みの項目指定から選択を作り、`save` は選択を JSON に変換します。`restore` は選択の JSON を読み、重複やキー、照合規則を検査して選択を復元します。

`export-parts` と `restore-parts` は[選択を列に分けた指定](../docs/selection-parts.ja.md)の出力と復元を測ります。実際の DB への入出力は含みません。`verify+restore` には保存した定義の読み込みと現在の定義との比較も含めます。`read` は復元済みの選択で注文を読み、単価を取得できた件数を数えます。ファイルへの読み書き、注文データの作成、起動時間は含みません。7 標本の中央値で時間と 1 操作あたりの割り当て量を表示します。

### 同じ選択の保存を二つの版で比較する

[配布版 v0.3.0](https://github.com/Immutive/StructuralView/releases/tag/v0.3.0) のパッケージを `artifacts/baseline` に置きます。[比較用プログラム](StructuralView.Benchmarks/Restore.cs)はパッケージの SHA-256 を照合し、同じ生成コードで両方の DLL を使います。JSON の一致と復元した単価の値・順番を確認し、`SaveSelection` を計測します。別プロセスでの短い計測では時間が大きくぶれたため、一つのプロセス内で両版を交互に動かします。必要なときだけ手動で実行します。

```sh
package=artifacts/baseline/Immutive.StructuralView.0.3.0.nupkg
project=benchmarks/StructuralView.Benchmarks
for target in net10.0 net11.0; do
  dotnet build "$project" -c Release -p:BenchmarkFramework="$target" -warnaserror
  for trial in 1 2 3; do
    dotnet "$project/bin/Release/$target/StructuralView.Benchmarks.dll" --save-pair "$package"
  done
done
```

2026-12-17 に v0.3.0（`fef8644`）と `ab04ed7` を、`af0cfe2` の計測コードで比較しました。Debian 13 x64、SDK 11.0.101、ワークステーション GC で、一つの論理 CPU に固定しました。各プロセスで予熱後の 7 標本の中央値を取り、3 プロセスの中央値を示します。共有環境でのばらつきは[各回の結果](results/2026-12-17-save-ab04ed7217b5.tsv)から確認できます。セットアップ、事前照合、ファイルの読み書きの時間を除きます。単価 128 件では両ランタイムとも割り当てが 18.5% 減りました。.NET 10 で単価 1 件の所要時間の中央値は 0.180 µs 増えました。

| ランタイム | 単価の件数 | v0.3.0 µs | ab04ed7 µs | v0.3.0 B | ab04ed7 B |
|---|---:|---:|---:|---:|---:|
| 10.0.16 | 1 | 3.753 | 3.933 | 1,328 | 1,056 |
| 10.0.16 | 16 | 38.841 | 25.958 | 14,944 | 12,152 |
| 10.0.16 | 128 | 299.964 | 192.474 | 116,808 | 95,200 |
| 11.0.1 | 1 | 2.780 | 2.044 | 1,328 | 1,056 |
| 11.0.1 | 16 | 28.248 | 20.627 | 14,944 | 12,152 |
| 11.0.1 | 128 | 220.078 | 155.595 | 116,808 | 95,200 |

## 表示用ツリーを使い回す費用

自作画面で左右の単価の表示文字列を走査する場合を [別に計測できます](StructuralView.Benchmarks/Display.cs)。

```sh
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --display
```

512 明細から単価を選び、8 件の変更、全件の変更、全件の追加、全件の削除を比べます。表示言語は日本語、数値書式はドイツ語です。追加・削除に伴う子項目の読み取りを含め、初回の表示を済ませてから測ります。

| 操作 | 計測に含む処理 |
|---|---|
| `display` | 比較結果から `ForDisplay` で表示ツリーを作り、両側の `Values` で `Text` の長さを合計 |
| `display-reuse` | 表示ツリーを保持し、同じ合計値を再計算 |

両行の `live_B` は比較結果を保持したまま表示用の比較結果を追加した場合の推定保持量です。入力値の再取得や再比較は 0 回です。これは画面の描画処理を含まない参考計測です。`--verify` の対象は次の節以降の条件です。

## 入力と事前検査

[入力](StructuralView.Benchmarks/Orders.cs) のインデックスを 0 から数えます。ID はインデックス + 7、単価は 1,200 + インデックス、数量は 1 です。左右に別の配列と明細を作り、変更対象の明細の単価だけを 0.50 増やします。順序とキー集合は同一です。

- `index` は位置、`key` は ID で照合します。`full` は全明細の単価と数量を比較し、`price` は全明細の単価だけを選びます。ID の取得回数は値の取得と分けて数えます。
- `None` は変更なし、`First` と `Last` は先頭または末尾の 1 件、`Sparse` はインデックス 31 から 64 件ごと（512 件では 8 件）、`All` は全明細を変更します。
- 小規模な入力と 64・256 件の境界を含む 0、1、2、63、64、65、255、256、257、512 件の計 200 条件で、変更の種類、経路、変更前後の値、順序、停止位置、評価回数を検査します。計時するのは 512 件です。
- `Sparse` の表示言語と数値書式は `ja-JP/ja-JP`、`en-US/en-US`、`ja-JP/de-DE` の 3 通りです。単価の訳と変更前後の書式を確認し、文字列と `StringWriter` の出力を改行 LF で全文照合します。

## 基準と測定範囲

[実行処理](StructuralView.Benchmarks/Scenario.cs) は、各組で同じ入力から同じ結果を返すことを確認します。`time_ratio` と `alloc_ratio` は同じ入力条件での対象の中央値を基準の中央値で割った値です。

| 基準 | 対象 | 1 操作で得る結果 | 時間比の上限 |
|---|---|---|---:|
| count | visit | `Compare(before, after).Changes.Count()` と `VisitChanges` による変更件数 | 1.5 |
| has | stop | `HasChanges` と最初の変更で停止する `VisitChanges` による変更の有無 | 2 |
| details | reuse | 新規比較または列挙済みの比較から、変更した明細の位置と単価の前後値を読み取った集計値 | 0.5 |
| markdown | writer | 差分を列挙済みの同じ比較から `RenderMarkdown` または `WriteMarkdown` で作る文字列 | 2 |
| warm/Reflection | warm/生成 | 作成済みの各定義を使い、新規比較で数える変更件数 | 2.5 |

[生成と Reflection](StructuralView.Benchmarks/Startup.cs) は同じ属性付き注文の全項目を対象に、キー照合と `Sparse` の差分列挙まで行います。`startup` は各手法を別プロセスで 3 回ずつ起動し、入力作成後の定義の初回取得から列挙完了までを測ります。プロセス自体の起動時間とビルド時間は含みません。生成ソースのバイト数と行数は実際のコンパイラー出力から取得します。

## 測定値と回帰判定

- [計測器](StructuralView.Benchmarks/Measurements.cs) は段階的コンパイルを無効にした単一スレッドで動作します。通常は各処理を 3 回実行してから、1 標本が約 2 ms 以上になるまで反復数 `iterations` を倍増し、最大 16,384 回にします。実行順を入れ替えながら 7 組を測り、1 操作あたりの時間の中央値・最小値・最大値を µs で出力します。
- `B/op` は `GC.GetAllocatedBytesForCurrentThread()` の差を反復数で割った値の中央値です。`live_B` は、入力と定義を保持したまま独立した結果 8 件を追加した前後で、完全 GC 後のヒープ使用量から断片化分を除いて求めた 1 件分の増加量です。3 回の中央値を使い、負の推定値は 0 にします。詳細では比較 1 件の保持量を両行に示し、表示では出力文字列だけを保持します。件数や真偽値だけを返し、結果の保持量を計測しない行は `-` で示します。保持量は GC の影響を受ける参考値です。
- `keys`、`prices`、`quantities` は左右を合わせたキー・単価・数量の取得回数、`equals` は値の等価比較回数です。キーのハッシュ計算は含みません。表示と再列挙ではすべて 0 回を要求します。生成と Reflection の比較には計数用の関数を挟まず、該当欄に `-` を出力します。
- 正しさの検査に失敗すると常に異常終了します。`--verify` では割当量と生成ソース量にも上限を設けます。時間比が 7 組中 5 組以上で上限を超える場合、反復数を 4 倍にして開始順を逆にし、再び 5 組以上で超えた場合に異常終了します。初回起動の時間と保持量は判定から外します。同じ実装に由来する両経路の一様な遅れは、この時間比だけでは検出できません。

割当量の上限は明細 512 件での実測値に余裕を加えた値です。変更数を C とし、B 単位で判定します。

| 対象 | 上限 |
|---|---:|
| visit、stop | 6,500 ＋ キー付きなら 7,000 ＋ 単価選択なら 4,500 |
| count | 50,000 ＋ min(20,000, 2,000 × C) ＋ 1,600 × C |
| details | count の上限 ＋ 400 × C |
| has / reuse | 50,000 / 512 |
| markdown、writer | 65,000 |
| startup / warm | 1,000,000 / 100,000 |
| 注文の生成ソース | 8,192 |

## 測定例

2026-12-14 に StructuralView 0.1.0 のソースで測定しました。Debian 13 x64、Intel Xeon Platinum 8573C、`DOTNET_PROCESSOR_COUNT=2`、ワークステーション GC、SDK 11.0.101、ランタイム 10.0.16、生成器のビルド依存は Microsoft.CodeAnalysis.CSharp 4.14.0 です。

キー付きの明細 512 件から単価を選んだ `key/price/Sparse` の例です。表示は日本語、数値書式はドイツ語です。比は上表の各組の基準に対する値です。

| 処理 | 中央値 µs | 最小～最大 µs | 時間比 | 割当 B | 割当比 | 保持 B | キー取得 | 単価取得 | 値比較 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| count | 91.787 | 83.360～110.344 | 1 | 54,232 | 1 | — | 1,024 | 1,024 | 512 |
| visit | 39.303 | 37.049～47.062 | 0.428 | 12,760 | 0.235 | — | 1,024 | 1,024 | 512 |
| has | 28.289 | 23.671～51.852 | 1 | 18,936 | 1 | — | 1,024 | 64 | 32 |
| stop | 20.969 | 17.788～24.858 | 0.741 | 12,760 | 0.674 | — | 1,024 | 64 | 32 |
| details | 90.430 | 86.695～129.375 | 1 | 60,632 | 1 | 55,248 | 1,024 | 1,024 | 512 |
| reuse | 0.410 | 0.400～0.555 | 0.00454 | 40 | 0.00066 | 55,248 | 0 | 0 | 0 |
| markdown | 54.102 | 50.175～57.788 | 1 | 35,696 | 1 | 1,616 | 0 | 0 | 0 |
| writer | 55.439 | 50.785～74.976 | 1.02 | 35,696 | 1 | 1,616 | 0 | 0 | 0 |

この入力では、変更を数えるだけなら `visit` の割当量は `count` の約 24% でした。詳細を再利用すると、比較 1 件の保持に約 55 KB を使い、再列挙ごとの割当量は 40 B でした。単価だけを選んだため、数量の取得は全行程で 0 回でした。

先頭だけを変更した `key/full/First` の `stop` では単価を左右 1 回ずつ取得し、末尾だけを変更した場合は計 1,024 回取得しました。照合用のキーは両方とも計 1,024 回取得しました。位置で照合する `index` ではキーの取得がありません。

この注文モデルで生成される C# コードは 76 行、5,725 B です。Reflection の追加生成量は 0 B です。初回は別プロセス 3 回の中央値で、Reflection が 218.9 ms、生成が 213.8 ms（0.977 倍）でした。定義を再利用した場合の中央値は順に 523.9 µs と 501.3 µs（0.957 倍）で、割当量はどちらも 57,992 B です。初回の計測値には JIT の時間も含まれます。再利用時の計測範囲はそれぞれ 406～2,755 µs と 409～1,317 µs で重なるため、この結果だけでは速度の優劣を判断できません。

## コミット間で性能を比較する

[比較記録と実測結果](https://github.com/Immutive/StructuralView/issues/68) では、同じランタイムと CPU を使い、2 版の測定順を交互に変えています。

1. 基準版と候補版を別のディレクトリで Release ビルドします。ビルド後に各ディレクトリで `--verify`、`--array`、`--display` をそれぞれ実行し、標準出力を別々のファイルに保存します。計算の追加を調べるときは [単価の共有](price-sharing.ja.md) の `--pricing` も使います。
2. 操作名と計測方法、件数、結果、該当する取得回数が同じことを確認します。各回で 2 版を順に実行し、3 回ずつの `median_us` の中央値と `B/op` を比べます。版の間の時間比は同じ操作の候補版の時間を基準版の時間で割ります。TSV の `time_ratio` は各実行内の別方式との比率です。
3. 変更を数える場合と、詳細を保持して再利用する場合を分けます。変更していない経路にも一様な遅れが見られる場合は、並行負荷、ランタイム、GC 設定をそろえて再確認します。単発の比率から上限を変更しません。

CI の判定は上記の `--verify` の範囲です。`--array`、`--display`、`--pricing` は個別の調査用です。実行環境や結果の保持範囲によって変動するため、初回起動や保持量も含め、これらの手動測定値をそのまま CI の合否には使いません。

自分のアプリの判断に使う前に[各実装が返す結果の範囲](Competitors/README.ja.md)を確認してください。
