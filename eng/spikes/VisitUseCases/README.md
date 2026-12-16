# 出荷の数量と変更を一度だけ読む場合と、繰り返し読む場合

[#65](https://github.com/Immutive/StructuralView/issues/65) の検証用です。[#9](https://github.com/Immutive/StructuralView/issues/9) で比較した注文の例を踏まえ、利用側が定義した構造体 `Quantity` を入れ子の中で単一値として扱います。ライブラリの公開 API だけを使います。

## 実行する

.NET 10 と 11 を用意し、リポジトリのルートで実行します。

```sh
dotnet build eng/spikes/VisitUseCases -c Release -warnaserror
dotnet run --project eng/spikes/VisitUseCases -c Release -f net10.0 --no-build
dotnet run --project eng/spikes/VisitUseCases -c Release -f net11.0 --no-build
```

計時を省く場合は各 `dotnet run` の末尾に `-- --check` を付けます。Linux で使用する CPU を 0 と 1 に限定する場合は、各コマンドの先頭に `taskset -c 0-1` を付けます。

## 何を確認するか

[入力と手書きの定義](Dispatch.cs)では出荷 512 件がそれぞれ梱包を 4 件持ちます。出荷 ID は 7 から順に付け、梱包は元の位置で照合します。先頭の出荷から 32 件ごとに、2 番目の梱包の数量だけを 10 増やします。左右の出荷順は同じです。

| `scope` | 出荷と梱包の指定 | 数量の件数 | 変更の件数 |
|---|---|---:|---:|
| Position | 出荷も位置で照合し、全件を選択 | 2,048 | 16 |
| Key | 出荷 ID で照合し、全件を選択 | 2,048 | 16 |
| Filter | ID で照合し、`Where` で `Included` が真の出荷を選択。先頭の 32 件から 32 件ごとに真偽が切り替わる | 1,024 | 8 |
| Single | `ByKey(7)` と `ByIndex(1)` で出荷 7 の 2 番目の梱包を選択 | 1 | 1 |

[実行処理](Program.cs)は、変更後の数量の合計（`values`）または数量の増減の合計（`changes`）を求めます。`all` では最後まで処理し、`first` では最初の数量または変更を受け取った時点で止めます。

| `method` | 数量の取得 | 変更の取得 |
|---|---|---|
| visit | `VisitValues` | `VisitChanges` |
| new | 毎回 `Read(after).Values` を列挙 | 毎回 `Compare(before, after).Changes` を列挙 |
| reuse | 同じ `StructureTree` の `Values` を再列挙 | 同じ `StructureComparison` の `Changes` を再列挙 |

`reuse` では、計測する範囲を事前に 1 回読みます。`first` なら初回も最初の 1 件で止めます。計測前に、入力を直接たどって得た期待値と、各方式の論理パス、数量、変更前後の値、通知順を照合します。数量の取得回数と停止の成否、再列挙時に再取得がないことも検査します。

## 出力を読む

- `count` は数量または変更の件数、`sum` は合計です。`keys` は出荷 ID、`conditions` は条件に使う `Included`、`packages` は梱包一覧、`quantities` は数量を取得した回数です。比較時は左右を足します。
- `median_us` は 1 回当たりの時間（µs）、`B/op` は `GC.GetAllocatedBytesForCurrentThread()` で調べた 1 回当たりの割当量の中央値です。入力、定義、再利用する結果の準備、パスの記録、取得回数の計測は計時から外します。計時中も各回の件数と合計を確認します。
- 段階的コンパイルを無効にし、各方式を予熱して 1 標本が約 5 ms に達するまで反復数を倍増します（最大 8,192 回）。実行順をずらして 7 標本を採ります。時間と割当量は観測用です。

## 使い分け

一度の集計には `VisitValues` と `VisitChanges`、同じ内容を何度も読む場合には `Read` と `Compare` の結果を使います。`Changes` の全件を読み終えると、次回は保存された変更を列挙できます。`Values` の再列挙では、入力を再取得しなくても結果の生成に割り当てが生じます。

条件に合う最初の数量だけを探す場合は、`Read(after).Values` も候補です。この版の Filter では先頭が条件に一致します。最初の数量で止めても、`VisitValues` は先に出荷 512 件分の条件を調べ、`Values` は 1 件分を調べます。どちらも出荷 ID は全件分読みます。最初の変更で止める場合は、両方式とも左右合計 1,024 件分の出荷 ID と条件を調べます。これらは現在の実装と入力で観測した回数です。

この例では梱包の追加や削除、出荷の並べ替えは発生しません。欠損した指定や、複数の指定を異なる順に並べた場合まで両方式の通知が同じになるとは限りません。
