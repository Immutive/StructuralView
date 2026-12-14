# 割引額を元の位置で比較する

[検証対象 #14](https://github.com/Immutive/StructuralView/issues/14) のうち、単一値の配列と `IReadOnlyList<T>` を扱う試作です。公開 API は検討中です。

```csharp
[GenerateStructureView("orders")]
internal sealed record Order(int[] Discounts);
```

割引額が `[10, 20]` から `[11, 15, 5]` に変わったとき、全体では 2 件の変更と 1 件の追加です。2 番目だけを選ぶと、20 から 15 への変更が 1 件です。

```csharp
var discounts = Order.StructureFields.Discounts;
var selected = Order.StructureView.Select(discounts.ByIndex(1));
var result = selected.Compare(new([10, 20]), new([11, 15, 5]));
```

- `discounts.All()` は全件、`discounts.Where(d => d > 17)` は左右どちらかが条件を満たす位置を選びます。後者では 20 と 15 を比較します。
- `WhereDisplayValue(style, test)` は翻訳や表示書式が反映された文字列を使います。関数を含む選択は保存対象外です。
- 行の中に割引額を持つ場合も、`Order.StructureFields.Lines.ByKey(7).Discounts.ByIndex(1)` のように親から順に指定します。

## 実行時の定義に使う入口

仮説は、要素の型さえ決まれば既存の列と単一値の処理を組み合わせて、生成・手書き・Reflection の 3 通りで同じ結果を得られることです。生成コードは利用アプリのアセンブリから公開 Builder を呼びます。試作では次の 1 メソッドを追加しています。

```csharp
var manual = StructureView.Define<Order>("orders",
    b => b.RepeatValues<int[], int>("Discounts", o => o.Discounts));
```

| 選択肢 | できること | 制約 |
|---|---|---|
| 単一値の列を登録する | `$.Discounts[1]` と配列の宣言型を保ち、既存の型付き比較を使う | 手書きでは列と要素の両方の型を指定する |
| 既存の `Repeat` で各要素に `Value` を登録する | 今の公開 API で記述できる | 経路が `$.Discounts[1].Value` となり、保存した選択やツリーが変わる |
| `StructureView.From<Order>("orders")` を使う | 配列をそのまま比較できる | 動的コード生成とメンバー情報を必要とし、Native AOT の対象外 |

[生成器テスト](../../../tests/StructuralView.GeneratorTests/Program.cs) で、配列、null を許す文字列、null を許す数値、入れ子の列挙値について調べます。生成コードが Reflection を呼び出したとき、3 通りの定義で選択を復元できないとき、余計な子項目や取得が生じたときは不合格です。

## 検証結果

- 3 通りの定義で割引額・手数料・コードの 6 件の変更が種類、経路、順序まで一致しました。定義の差分は 0 件です。列の null、要素の null、指定位置の欠損も区別できました。
- 512 件の末尾だけを選ぶと、値取得と再表示を通じてその位置だけを 1 回読みました。先頭で停止すると先頭だけを 1 回読みました。翻訳済みの列挙値で絞り込む例でも、選択外の項目を読みません。
- `Order(int[] Discounts)` で生成されるコードは 43 行、3,130 バイトです。単一値の列を含むモデルごとに、要素の指定に使う `Values<TValue>` を 1 種生成します。
- .NET 10 の実パッケージを参照し、Linux x64 の通常実行と Native AOT で保存した位置を復元できました。Native AOT では生成と手書きだけを使います。

### 1 回あたりの割り当て量

.NET 10.0.16、Linux x64、`int[]` 4,096 件をすべて 1 ずつ増やし、先頭から全件が変更された入力を使いました。各処理を 4 回実行した後、12 回分の `GC.GetAllocatedBytesForCurrentThread` の差を 1 回あたりに換算しています。入力作成の費用は含みません。表示値は保持量や実行時間を表しません。

| 実行経路 | VisitValues 全件 | VisitChanges 全件 | VisitChanges 先頭停止 | Compare で Changes 全件 | Compare で HasChanges |
|---|---:|---:|---:|---:|---:|
| 通常実行の生成・手書き・Reflection 各経路 | 1,632 B | 5,672 B | 5,672 B | 1,757,168 B | 7,944 B |
| Native AOT の生成・手書き各経路 | 1,488 B | 5,480 B | 5,480 B | 1,756,960 B | 7,752 B |

最初のビュー作成時の割り当て量も出力します。実行順で初期化済みの型が変わるので、初回の経路間の優劣には使えません。

## 採用判断と残る範囲

同じ比較処理と選択の保存形式を再利用できるので、単一値の列をそのまま扱う案を推奨します。手書きで `RepeatValues` と呼ぶか `Repeat` のオーバーロードとするか、生成する型の名前は公開前に確認します。配列の配列、矩形配列、辞書、集合、Flags の展開、位置を持たないコレクション、null を許すオブジェクト要素はこの試作の対象外です。

## 再実行する

リポジトリのルートで実行します。初回は未使用のローカルパッケージディレクトリを指定します。

```bash
dotnet run --project tests/StructuralView.GeneratorTests -c Release -warnaserror
app=eng/spikes/ScalarSequences14
version=0.1.0-spike.14
work=$(mktemp -d)
dotnet pack src/StructuralView -c Release -warnaserror -p:PackageVersion="$version" -o "$work/feed"
args=(-c Release -warnaserror -p:ConsumerVersion="$version" -p:RestorePackagesPath="$work/packages" -p:RestoreAdditionalProjectSources="$work/feed")
dotnet build "$app" "${args[@]}"
dotnet "$app/bin/Release/net10.0/ScalarSequences14.dll"
dotnet publish "$app" "${args[@]}" -r linux-x64 -p:PublishAot=true -o "$work/native"
"$work/native/ScalarSequences14"
```
