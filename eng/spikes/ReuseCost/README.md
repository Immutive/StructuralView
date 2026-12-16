# 先に読んだ注文の変更件数を調べる（#62 の試作）

変更前の注文だけが先に届き、明細を表示した後で変更後の注文が届く場合を調べます。[試作 d792d8d](https://github.com/Immutive/StructuralView/tree/d792d8d) の `CompareTrees` と `TryGetNode` を使います。いずれも検証用の API です。

両方の入力がそろっていれば、最初に `schema.Compare(before, after)` を作り、同じ結果の `Before`、`After`、`Changes` を使えます。[現行の使い方](https://github.com/Immutive/StructuralView/blob/b4357a9/tests/ChangeReuse/TreeReuse.cs)

## 再現手順

この検証ブランチのルートで .NET 11 SDK と .NET 10・11 のランタイムを使います。

```sh
project=eng/spikes/ReuseCost
dotnet build "$project" -c Release -warnaserror -m:1 -p:UseSharedCompilation=false
for tfm in net10.0 net11.0; do
    dotnet "$project/bin/Release/$tfm/ReuseCost.dll"
done
```

現行版の `Compare` とも照合できます。次の手順は比較用の版を一時ディレクトリに展開し、同じプログラムから試作専用の操作を除いて実行します。

```sh
project=eng/spikes/ReuseCost
root=$(mktemp -d)
git archive b4357a9 Directory.Build.props global.json src | tar -x -C "$root"
dotnet build "$project" --artifacts-path "$root/artifacts" -p:BaselineRoot="$root" \
    -c Release -warnaserror -m:1 -p:UseSharedCompilation=false
for tfm in net10.0 net11.0; do
    dotnet "$root/artifacts/bin/ReuseCost/release_$tfm/ReuseCost.dll"
done
```

[Program.cs](Program.cs) は各操作の件数と、明細一覧・ID・単価・数量の取得回数を検査します。不一致なら例外で終了します。予熱時は差分の内容も確認します。

## 条件

- 各注文は 10,000 件の明細を持ちます。変更前後で別の配列と別の明細を作り、入力は以後変更しません。全件同値の場合と、先頭から 10 件おきに単価を 1 上げた場合を測ります。
- `position` は位置、`key` は 0 からの連番の整数 ID、`key-gap` は 0、2、4 と続く ID で照合します。`key-swap` は変更後だけ先頭の 2 件を入れ替え、単価の変更 1,000 件と並べ替え 1 件を確認します。
- 毎回 `Read` で独立した左右のツリーを作り、`read-values` で両側の `Values` をすべて列挙します。比較と検索の測定からこの準備を除きます。`left-unevaluated` だけは変更前を別の未評価のツリーに置き換えます。
- Linux x64、SDK 11.0.101、Release、階層型コンパイル無効、実行スレッドを CPU 2 に固定して測りました。各条件を 1 回予熱し、続く 7 回の中央値を示します。`B/op` は `GC.GetAllocatedBytesForCurrentThread()` の差分です。実行後に残るメモリ量や処理時間は測っていません。環境によってバイト数は変わります。

## 変更件数を数えるための追加の割り当て量

単位は 1 回あたりのバイトです。各欄は .NET 10.0.16 / .NET 11.0.1 の順です。

| 照合 | 変更件数 | 試作で取得済みの両ツリーを比較して数える | [b4357a9](https://github.com/Immutive/StructuralView/tree/b4357a9) で元の入力を比較して数える |
|---|---:|---:|---:|
| 位置 | 0 | 30,024 / 29,960 | 511,184 / 511,024 |
| 位置 | 1,000 | 394,952 / 394,888 | 1,205,488 / 1,205,312 |
| キー | 0 | 30,032 / 29,968 | 489,384 / 489,192 |
| キー | 1,000 | 370,960 / 370,896 | 1,306,992 / 1,306,784 |
| キー、連番以外 | 1,000 | 370,960 / 370,896 | 1,711,376 / 1,711,168 |
| キー、並べ替えあり | 1,001 | 1,206,272 / 1,206,200 | 3,499,800 / 3,499,584 |

**比較だけが目的なら、先に両側の値をすべて取得する必要はありません。** たとえば試作でキー順を保つ場合、上表の外で `read-values` に 15,784,704 / 15,784,480 B を使いました。すでに値を表示していた場合に、この分を使い回せます。

キー順を保って単価が 1,000 件変わるときの操作を分けると、次のようになります。右端は一覧、ID、単価、数量の順で、両側の合計です。

| 試作の操作 | B/op | 取得回数 |
|---|---:|---|
| `compare-trees` で比較結果を作る | 392 / 376 | 0、0、0、0 |
| `count-first` でその結果の `Changes.Count()` を初めて呼ぶ | 370,568 / 370,520 | 0、0、0、0 |
| `count-again` で同じ結果を再び数える | 40 / 40 | 0、0、0、0 |
| `compare-trees-count` で同じ両ツリーから新しい比較を作って数える | 370,960 / 370,896 | 0、0、0、0 |
| `left-unevaluated` で変更前が未評価のまま比較して数える | 765,440 / 765,296 | 1、10,000、10,000、10,000 |
| `compare-inputs-count` で元の入力から `Compare` を再実行して数える | 1,307,264 / 1,307,040 | 2、20,000、20,000、20,000 |
| `compare-inputs-again` でその結果を再び数える | 40 / 40 | 0、0、0、0 |

現行版でも `compare-inputs-again` は 40 / 40 B、追加の取得は 0 回でした。一度全件を数えたら比較結果を保持することで、再び比較を組み立てる費用を省けます。

## 初回の費用が生じる場所

内訳の調査では比較をもう一つ作り、[内部の変更](../../../src/StructuralView/Engine/Runtime/Comparison.cs)を先に数えます。`GetInternalChanges` が試作の非公開フィールドを参照するのは、この調査だけです。Reflection による準備を終えてから測ります。

- キー順を保つと、`internal-count` は 257,880 / 257,832 B でした。通常の `count-first` との差は 112,688 B で、位置による照合でも同額です。変更 0 件の差 120 B を引くと 112,568 B です。これは x64 で[公開用の変更とそのリスト](../../../src/StructuralView/StructureTree.cs)を作る費用の見積もりと一致します。変更 1,000 個を各 96 B として 96,000 B、リストが容量 4 から 1,024 まで倍増する間に作る配列が計 16,568 B です。
- 内部の全件列挙を終えた後、初めて公開側を列挙する `public-after-internal` は 112,720 / 112,720 B でした。内部のキャッシュをたどる経路を使うため、上の差額とはわずかに異なります。
- 先頭の 2 件を入れ替えると `internal-count` は 932,712 / 932,656 B、`public-after-internal` は 273,200 / 273,200 B です。[照合](../../../src/StructuralView/Engine/Runtime/InspectionComparison.cs)で残存する全キーの前後の順序を作り、[並べ替えの検証](../../../src/StructuralView/Engine/Runtime/Change.cs)を行います。公開側でも両方の順序を配列にします。この例では、並べ替え 1 件が各 10,000 件のキーを伴います。

## 以前の値が見つからないとき

`find-first` では、全件列挙済みのツリーの末尾の値を既知のパスで検索します。公開ノードを初めて作ると 3,880 / 3,768 B、同じ位置を再検索する `find-again` は 0 / 0 B でした。追加の取得はどちらも 0 回です。

`CheckBoundaries` では次の二つを区別します。

- 変更前に明細 7 が存在しなければ、変更前の `TryGetNode` は `false` を返し、比較では `Added` になります。
- 単価 100 以上を選び、明細 7 が 100 から 50 に下がると、単独で読んだ変更後ツリーでは見つかりません。左右の条件を合わせた比較では `Modified` となり、比較結果の `After` から 50 が見つかります。単独の結果はそのままで、単価は左右それぞれ 1 回の取得で済みます。

値が null でも項目が存在すれば、`TryGetNode` は `true` を返します。[未選択・null・キーの実際の表記を確認するテスト](../../../tests/ChangeReuse/Program.cs)

試作は同じスキーマインスタンスから `Read` したツリーの組だけを受け付けます。別の比較結果の片側や異なる選択を渡せないこと、未取得の値と取得に失敗した値の扱いは[再利用のテスト](../../../tests/ChangeReuse/TreeReuse.cs)でも確認できます。
