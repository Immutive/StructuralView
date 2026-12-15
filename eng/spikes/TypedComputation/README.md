# 幅・対角線・面積を一度の取得で計算する（#43）

[検証コード](Program.cs) は、同じ箱の幅と高さを複数の計算で使う。幅 3、高さ 4 の対角線は 5。幅 6、高さ 8 との比較では対角線が 10 に変わる。元の幅、対角線、両者の和を選び、画面と帳票に同じ結果を渡しても、左右それぞれ幅と高さの取得は各 1 回、各計算も 1 回だった。

以下の `WithCalculation` はこのブランチの内部検証用。公開 API と数式の文法は未決定。

```csharp
var fields = Parcel.StructureFields;
var schema = Parcel.StructureSchema.WithCalculation("Diagonal", new("cm", "diagonal/v1"),
    v => Math.Sqrt(v[0] * v[0] + v[1] * v[1]), fields.Width, fields.Height);
var diagonal = schema.GetField<double>("Diagonal");
var selected = schema.Select(fields.Width, diagonal);
var values = selected.Read(new Parcel(3, 4)).Values.Select(x => x.Value);
// 3, 5
```

## 何を共有するか

- 登録時に同じスキーマの既存の単一値であることを検査し、[定義の構築時に項目の位置を解決する](../../../src/StructuralView/Engine/ComputedMember.cs)。計算に必要な値を指定順に `ReadOnlySpan<T>` で渡す。アプリが指定した単位や計算規則 ID を保持する。
- 単件では既存の `MemberNodes` から値を読む。単一値の明細一覧では各 `TypedColumn` の同じ入力位置を読む。計算結果も通常の単一値と同じ仕組みで保持する。計算の中で別の `Read` を始めない。
- `Select` で出力に含めなかった項目も、選んだ計算の入力になれば取得する。計算を選ばず、他の計算もそれを必要としなければ、その計算は実行しない。同じ入力で新しい `Read` を呼べば別の評価を開始する。
- 生成・Reflection・手書きの間で選択を復元し、位置指定、キー指定、並べ替え、並行列挙、Getter と計算の例外、複数の計算の連鎖、Visitor を検証した。テストでは式の代わりに C# 関数を渡す。

## 実行と測定

```sh
dotnet build eng/spikes/TypedComputation -c Release -warnaserror
for version in 10 11; do
  DOTNET_TieredCompilation=0 dotnet eng/spikes/TypedComputation/bin/Release/net$version.0/TypedComputation.dll --measure
done
```

[測定コード](Timings.cs) は幅・対角線・面積を選び、単件は値を合計して 20、キー付き 512 明細は 8 明細で幅と高さを 3, 4 から 6, 8 に変え、差分を最後まで数えて 24 件を確認する。取得回数は幅と高さの合計で、比較では左右の合計。入力と定義を構築し、回数の検算を済ませてから計測する。`--measure` を省くと検算のみを行う。

| 処理 | 方法 | 取得回数 | .NET 10 µs | .NET 10 B | .NET 11 µs | .NET 11 B |
|---|---|---:|---:|---:|---:|---:|
| Read | C# で直接取得 | 5 | 0.957 | 3,272 | 1.312 | 3,232 |
| Read | 各計算で再度 Read | 5 | 2.716 | 8,440 | 3.057 | 8,320 |
| Read | MapSource と Lazy | 2 | 1.057 | 3,600 | 1.362 | 3,544 |
| Read | この試作 | 2 | 1.050 | 3,352 | 1.155 | 3,312 |
| Compare | C# で直接取得 | 5,120 | 119.773 | 102,304 | 174.802 | 101,904 |
| Compare | 各計算で再度 Read | 5,120 | 1,683.253 | 5,394,336 | 2,104.778 | 5,312,016 |
| Compare | この試作 | 2,048 | 155.258 | 112,736 | 192.546 | 112,272 |

測定対象は `d0b3951`、Debian 13 x64、4 CPU、SDK 11.0.101、Runtime 10.0.16 / 11.0.1、Workstation GC。処理順を入れ替えて 3 周予熱後、単件は 4,096 回、比較は 4 回を 1 標本とし、13 標本の中央値を 1 操作あたりで表示した。割当量は `GC.GetAllocatedBytesForCurrentThread` で測定した。共有環境での参考値で、細かな時間差は再現しない場合がある。数式の解析や構文検査、保存の費用は含まない。

512 明細では再度 Read する方式の割当量を約 98% 削減できた。取得関数が単純な場合、C# で直接計算する方式の方が比較は速く、割当量も少なかった。重い取得や重複を許さない処理で共有の効果が大きいと考えられる。

## 未検証・制限

- 同じ階層の double または decimal だけを使う。式ごとに入力は 0～32 個まで。異なる数値型の混在、null、親子間の参照、計算項目によるキー指定は対象外。
- 同じオブジェクト内で複数のページをまたぐロックの順序は未検証。試作は計算を含む階層を 64 項目までに制限する。幅の広いモデル、深い計算の連鎖と保持メモリの検証が残る。
- 再利用可能な定義へ順に追加する。MapSource や独立 ID の付いた拡張の後からの追加、任意の計算処理の意味の変化の検出は扱わない。

## 定義を変換する順序

幅から対角線を、その両方から余裕を含む長さを計算します。必要な項目を先に除くと、定義の構築時に例外が発生します。余裕を含む長さ、対角線、幅の順なら除外できます。除外した幅の ID で計算項目を再登録することはできません。[検証コード](Program.cs) では、キーと位置で照合する一覧の両方で、余裕を含む長さだけを除いた後も対角線の選択を復元でき、入力を各 1 回だけ読むことを確かめます。
