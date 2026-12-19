# 差分の検出と計算項目の処理を他の実装と比べる

[English](README.md) ・ [性能測定](../README.ja.md) ・ [ガイド一覧](../../docs/README.ja.md)

注文の更新を知らせるには、変更が一つでもあると分かれば足ります。監査では、どの明細のどの値が変わったかが必要です。ここでは、**同じ入力から同じ答えを得る操作**ごとに、時間と割り当て量を比べます。

[測定結果の一覧](../README.ja.md#他の実装との比較) ／ [日時別の記録](results/) ／ [競合比較の実行履歴](https://github.com/Immutive/StructuralView/actions/workflows/competitors.yml)

単価の変更を探す場合は差分の列、計算した金額を作る場合は取得の列を見ます。照合や集計をアプリで実装する範囲も確認してください。たとえば [52884938f6e1 の記録](results/2026-12-17T233433Z-52884938f6e1/README.md)では同じランタイム、入力、操作で、期待した結果が一致した条件の倍率を読みます。資源上限で省いた条件には順位を付けません。

## 比較の範囲

★ は各製品の機能を使って確認、○ はアプリ側の処理を組み合わせて確認、空欄に相当する「—」は今回の対象外です。未検証の機能の有無は判断できません。

| 実装 | 単価の差分 | 金額の取得 | 金額を ID で照合 | 4 項目の比較と再利用 | ID と計算項目を選択 |
|---|---|---|---|---|---|
| StructuralView | ★ | ★ | ★ | ★ | ★ |
| CompareNETObjects | ★ | — | — | — | — |
| SmartObjectDiffKit | ★ | — | — | — | — |
| ObjectDiff.Net | ★ | — | — | — | — |
| aqua-graphcompare | ★ | — | — | — | — |
| Mapster、Mapperly | — | ★ | ○ 辞書 | ○ | — |
| Mapster + CompareNETObjects | — | — | ★ | — | — |
| DeltaMapper、JetMapper | — | ★ | — | — | — |
| Mapsicle.Audit | — | ★ | — | ★ | — |
| Dictionary | — | — | ○ | — | — |
| JSON の 2 構成、XML | — | — | ○ | — | — |
| GraphQL.NET | — | — | — | — | ★ |

<a id="明細の単価が変わったか"></a>

### 特定の要素の値が変わったか

[差分比較](Diff/DiffCases.cs)では 128・1,024・4,096 件の明細を使います。添字 `i` に対して ID は `50000 + i`、単価は `i + 1`、変更後は符号を反転します。変更なし、先頭だけ、末尾だけ、0 番から 10 件ごと、全件の 5 通りです。左右は別の不変入力でキーは一意、集合と順序は同じです。

| 操作 | 取得するもの | 計測に含める範囲 |
|---|---|---|
| `full` | 全変更 | StructuralView は `Changes.ToArray()`、他製品は全件の比較結果を返すまで。各製品の持つ付加情報は異なります |
| `count` | 件数 | 各実装の結果から件数を取得。StructuralView は列挙と `VisitChanges` の両方を測定 |
| `any` | 変更の有無 | StructuralView は `HasChanges` と最初の通知で止める `VisitChanges`、CompareNETObjects は差分の上限 1、他製品は比較結果の判定 |

StructuralView は生成した定義を基準に、Reflection の定義も測ります。CompareNETObjects は順序を無視して `CollectionMatchingSpec` に ID を指定し、SmartObjectDiffKit は `DiffKey`、ObjectDiff.Net は `MatchCollectionElementsByKey`、aqua-graphcompare は `ObjectKey` を使います。

計時前に種類、明細 ID、項目、旧値と新値、件数、有無を確認します。結果が異なる外部実装は同じ条件の 3 操作を `incompatible` として外します。aqua-graphcompare は割り当てを抑えるため、128 件を超える入力を `budget` として除外します。予期しない例外や基準の不一致があると測定は失敗します。

[順序や欠損の検査](Diff/Features.cs)では、ID 73 の重複、3 件の並べ替え、追加・削除・単価変更・残存キーの順序変更が同時に起きる入力、空からの追加、子の追加・変更、辞書の欠損と null、矩形配列の値と形状を調べます。通知の意味と粒度が異なるので、各製品が返した件数や例外名を記録します。

<a id="計算した金額を取得して比較する"></a>

### 計算結果を取得して比較する

[入力と期待値](Views/ViewCases.cs)を作り、計算式は数量 × 単価に統一します。StructuralView の基準は計算項目を宣言した手書きの定義です。

- [単品](Views/SingleLine.cs) の `read` は 2 × 20 の取得、`pair` は 4 × 10 に変えても同額の場合と 2 × 21 に変えて 40 → 42 になる場合です。Mapster と [Mapperly](Views/LineMapper.cs) は投影した整数をアプリが比較します。DeltaMapper は更新先の作成と Patch、Mapsicle.Audit は変換と変更検出、JetMapper は入力ごとの Builder と差分取得を含みます。
- [一覧](Views/KeyedAmounts.cs) の `keyed` は 128・1,024 件の変更なし、末尾 1 件、全件の 3 通りです。変換や文書作成から、変更した ID・旧金額・新金額のリストができるまでを測ります。辞書は左右で ID が一意かつ同じ集合という前提を利用します。Mapster と CompareNETObjects の組み合わせはパスから ID を取り出す処理も含みます。JSON は ID をキーとするオブジェクトを直接作り、XML は直列化して XMLUnit で ID を照合します。右側を逆順にした入力でも照合結果を検査し、計時時は同順にします。
- [4 項目](Views/FourAmounts.cs) は12 個単位の箱数、金額のうち 100 を超えた分、単価を 10 で整数除算した価格帯、金額の順です。入力は変わっても計算結果は同じ場合、最初だけ、最後だけ、すべて変わる場合を調べます。`four-any` は有無、`four-full` は比較して全変更を集計、`four-reuse` は取得済みの結果だけを再集計します。Mapster と Mapperly の比較と一覧化には専用のアプリコードを使います。
- [機能の確認](Views/ViewChecks.cs)では、StructuralView の選択の保存と復元、GraphQL.NET の問い合わせ、件数の増減と順序変更、JSON パッチの適用を検査します。通信やファイル出力は測定しません。

## 数値の読み方

[計測処理](Program.cs)では入力作成や事前の照合を除き、比較のたびに新しい結果を得ます。再利用は別の操作として測定します。定義や設定、変換関数は再利用できる場合に事前に準備します。初回起動や JIT の時間は対象外です。

.NET 10 と 11 でそれぞれ実装の実行順を正順、逆順、正順、逆順とする 4 プロセスを使います。各条件で 1 バッチが約 2 ms 以上になるまで反復数を倍増します（最大 524,288 回）。さらに 2 バッチで準備し、7 バッチの 1 操作あたりの時間と割り当て量の中央値を記録します。時間は経過時間、割り当て量は現在のスレッドのマネージド割り当てで、GC 後の保持量は含みません。

[全条件と機能検査](matrix.py)の重複や欠落、対象ランタイム、計測順、検査結果、計測値の範囲を確認してから[集計](report.py)します。`measurements.tsv` に 4 回の中央値、時間の最小・最大値、同じ入力・操作の StructuralView に対する時間比と割り当て比を出します。基準が 0 の比や測定対象外は `NA` です。異なる環境の数値や、返す情報量の違う操作から一律の速さは判断できません。

## 測定するタイミング

- リリース候補が固まったら、[前回の記録](../README.ja.md#他の実装との比較)と候補を照合します。測定対象や条件が変わった場合は、配布を検討しているコミットで測定します。
- キー照合、遅延評価、変更の列挙、計算項目などを大きく変えた場合は、統合後の代表的なコミットで測定します。改善幅を確認する場合は、変更前後で測定コードと環境をそろえます。
- 比較対象の版、.NET、入力や判定方法を変えたときは、結果の意味や除外条件も再確認します。同じコミットと条件の記録があれば、その記録を使えます。

[専用ワークフロー](../../.github/workflows/competitors.yml)を手動で起動します。通常の PR や push、定期実行、配布処理では動きません。通常 CI の[性能回帰検査](../README.ja.md)と[公開版との対測定](../../docs/assurance.ja.md#新旧のパッケージを同じ入力で測る)は継続します。競合製品との倍率はリリースの合否に使いません。

## 測定と記録

Linux x64、[指定の SDK](../../global.json)、.NET 10 と 11 のランタイム、Python 3.10 以上を使用します。リポジトリのルートから実行します。比較専用の[プロジェクト](Competitors.csproj)は同じコミットの本体と生成器を参照し、[外部パッケージ](packages.lock.json)をロックした版で復元します。通常のソリューションと配布物にこれらの依存は加わりません。

| 目的 | コマンド | 出力先 |
|---|---|---|
| 集計の異常系を検査 | `python3 -m unittest discover -s benchmarks/Competitors` | 端末。外部パッケージの復元なし |
| 実装中に答えと検査対象を確認 | `python3 benchmarks/Competitors/run.py --check` | 端末。計時なし |
| 測定結果を手元で確認 | `python3 benchmarks/Competitors/run.py` | `artifacts/competitors/` |
| 測定結果を Git に残す | `python3 benchmarks/Competitors/run.py --record` | `benchmarks/Competitors/results/` |
| 保存した記録を再検査 | `python3 benchmarks/Competitors/run.py --verify "$REPORT_DIR"` | 端末。再計測なし |

`REPORT_DIR` には一回の記録を収めたディレクトリを指定します。たとえば `REPORT_DIR=benchmarks/Competitors/results/2026-12-16T233718Z-5d423145fb45` です。

測定時は変更のない作業ツリーを使い、ほかの負荷を避けます。各回に UTC の日時とコミット ID を付け、すべての検査が通った段階で新しいディレクトリを作ります。以前の記録は上書きしません。

GitHub では [Actions の Competitors](https://github.com/Immutive/StructuralView/actions/workflows/competitors.yml) で対象のブランチまたはタグを選び、Run workflow を実行します。完了後に概要と成果物を確認します。ローカルと GitHub のどちらか一方で測れば足ります。

GitHub で測定した場合は、GitHub CLI にログインした上で、実行 URL の `/runs/` に続く番号をシェル変数 `RUN_ID` に設定します。測定したコミットで以下を実行すると、空の一時ディレクトリにダウンロードして照合できます。

```sh
download="$(mktemp -d)" &&
gh run download "${RUN_ID:?}" --name competitor-report --dir "$download" &&
python3 benchmarks/Competitors/run.py --verify "$download"/*
```

GitHub から取得した場合は `$download` 内の日時付きディレクトリを、同名の記録がないことを確かめて `benchmarks/Competitors/results/` にコピーします。手元で `--record` を使った場合は、そこに記録が作られます。どちらの場合も結果ディレクトリ全体を Git に追加し、[日本語](../README.ja.md)と[英語](../README.md)の一覧から新しい記録へのリンクを同じ PR に含めます。記録を再検査するときは、測定したコミットの集計コードを使います。測定表だけを手で修正せず、検査条件を変更したら再測定します。
