# 明細を位置から ID の照合に切り替える

[#12](https://github.com/Immutive/StructuralView/issues/12) と [#13](https://github.com/Immutive/StructuralView/issues/13) の検証案。
[実行例と回帰テスト](../../../tests/StructuralView.ViewKeys/Program.cs) はこのブランチだけで使える。

## 注文の他の項目を残す

元の注文には送料と明細がある。明細 7 と 8 を入れ替え、明細 7 の単価を 100 から 50 に変える。
元の型には照合キーの指定がない。編集できるモデルには引き続き `[StructureKey]` を使える。

```csharp
var fields = Order.StructureFields;
var generated = Order.StructureView;
var byId = generated.WithKey(fields.Lines.Source, fields.Lines.Id, policyId: "line-id");
var lines = byId.Repeat(fields.Lines.Source);
var chosen = byId.Select(fields.Shipping, lines.ByKey(7).Get(fields.Lines.Price));
```

- `WithKey` は照合方法を変えた新しい定義を返す。注文をもう一度定義せずに送料を選べる。元の定義では引き続き先頭の明細が 7 から 8 に変わる。
- 生成済みの `fields.Lines` は位置に対応したままなので、`byId.Repeat(fields.Lines.Source)` で新しい定義の明細を取得する。誤った `ByIndex` と異なる型のキーは入力を読む前に拒否する。
- `Select` の後で `Compare` すると選択した単価の変更だけが残る。全体を比較してから表示上で単価を隠すと、元の結果には並べ替えと単価変更の両方が残る。

モデルを編集できない場合は次のように指定する。

```csharp
var source = StructureView.From<Invoice>("invoice");
var originalRows = source.Repeat<CodeLine>("Lines");
var code = originalRows.Element.Field<string>("Code");
var exact = source.WithKey(originalRows, code, StringComparer.Ordinal, "exact");
var ignore = source.WithKey(originalRows, code, StringComparer.OrdinalIgnoreCase, "ignore-case");
```

## 仮説と結果

同じ取得関数を持つ型付きの項目なら既存の照合と値の取得を共有できるはずである。
照合方法が他の一覧に漏れる、別の明細を誤って選ぶ、再出力で再取得する、キー規則の変更を見落とす場合は採用を保留する。

| 確認事項 | 生成と Reflection の結果 |
|---|---|
| 定義作成、構造の保存と選択の復元 | 入力取得 0 回。生成側の選択を Reflection でも復元 |
| 2 明細ずつの全体比較と Markdown・HTML の出力 | 並べ替え 1 件と単価変更 1 件。両側で ID 4 回、単価 4 回 |
| 明細 7 の ID、単価、追加した税額だけを比較 | 左右合計で ID 4 回、単価 2 回。変更後の選択値は 50、7、5 |
| 任意の関数でキーを計算 | 2 件のキー取得を同じ結果の再列挙で再利用。式の中で別途読んだ値の共有は推測しない |
| 位置指定で保存した選択、キーの型違い | 入力取得前に拒否。入力中の重複キーは取得時に拒否 |
| 同じ元定義から ID と別の整数キーで分岐 | 最初の試作では同じ型の別キーの選択を受理。分岐ごとに宣言を区別すると実行前に拒否 |

## キー規則の変更を検出できる範囲

明細のコードが `a` で、保存された選択が `A` のとき、大小文字を区別するなら欠損、区別しないなら取得成功になる。

- 定義の保存では、`WithKey` と既存の `Repeat` に指定した `policyId` を記録する。宣言のある場合のみ外側の定義形式を 2 として試した。新旧の `ExportStructure` を JSON で往復して比較すると `KeyPolicyId` の違いを 1 件検出できた。未宣言の形式 1 も読める。
- 選択の保存形式は 1 のまま。選択だけを復元すると、上記の `A` の扱いの変化を見過ごす。以前の照合規則と選択の両方を照らすには、定義を別に保存して比較する必要がある。
- 両方とも規則を宣言しない場合や、異なる処理に同じ ID を使った場合は検出できない。キーの作り方と等価判定の意味を変えたら、アプリが ID を変える必要がある。規則の未宣言と同一性の確認済みは区別する。

## 再現手順

```sh
python3 eng/verify.py
dotnet publish tests/StructuralView.AotSmoke -c Release -r linux-x64 -warnaserror -m:1 -o artifacts/aot
artifacts/aot/StructuralView.AotSmoke
DOTNET_TieredCompilation=0 dotnet tests/StructuralView.ViewKeys/bin/Release/net10.0/StructuralView.ViewKeys.dll --measure
```

ローカルでは `eng/verify.py` が成功し、上記の追加テストが .NET 10 と 11 で動作した。生成側の変換、選択の復元、値取得を含む Linux x64 の Native AOT 実行も成功した。

### 比較 1 回の測定値

.NET 10.0.16、Linux x64、Release。512 明細のうち 8 件の単価だけを変更して、`Compare(a, b).Changes.Count()` を計測した。
ビュー構築と入力作成は計測外。1 回につき ID と単価を左右合計で各 1,024 回読んだことを確認した。
128 回の準備後、30 回ずつ 11 組での中央値を 1 標本とし、プロセスを分けて 6 標本を取得した。

| 定義方法 | 時間の範囲 | 割り当て |
|---|---:|---:|
| 生成と WithKey | 125.3〜274.7 µs | 39,552 B |
| Reflection と WithKey | 132.9〜284.1 µs | 39,552 B |
| 親と明細を手書きで定義 | 127.8〜285.9 µs | 39,552 B |

全標本で呼び出し元スレッドの割り当ては同じだった。共用環境で時間のばらつきが大きく、処理速度の優劣は判断できない。保持メモリと定義の作り直しの費用は未計測。

## 製品への提案

まず既存のビューの変換として進める。試作の対象は最上位に直接定義した位置照合のオブジェクト列で、`IReadOnlyList<T>` として読めるものに限定した。計算項目を別の定義から追加する場合は先にキーを指定する。変換後の一覧には `ByKey` の型を実行時に検査する既存の操作を使う。

公開前に、入れ子と合成後の定義、既にキーを指定した一覧の扱い、元のコレクション型の保持、選択の復元時にどの範囲の互換性まで保証するかを決める。エンジンでは対象メンバーだけを差し替えて親を再構築した。不要な定義の再構築と、照合に使う項目が多言語表示の列挙値である場合のキー書式の再利用は追加検証が必要。
