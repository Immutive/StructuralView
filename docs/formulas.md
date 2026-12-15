# 注文の単価と数量から税込額を求める

[#43](https://github.com/Immutive/StructuralView/issues/43) の製品候補です。以下は[このブランチで実行できる例](../tests/StructuralView.FormulaTests/Program.cs)です。数式側の型は内部用で、パッケージは配布していません。

## 使える項目を選ぶ

明細ごとに単価は decimal、数量は int です。式で使う項目だけを登録し、日本語の表示名を指定します。例では丸めの確認のため金額を小数第 2 位まで求めます。

```csharp
var fields = Line.StructureFields;
var scope = new FormulaScope<Line, decimal>(Line.StructureSchema, inputs =>
{
    inputs.Allow("unit-price", fields.UnitPrice);
    inputs.Allow("quantity", fields.Quantity);
});
var names = scope.Names(CultureInfo.GetCultureInfo("ja-JP"),
    field => field.MemberId == "UnitPrice" ? "単価" : "数量");
var rule = new Rule("gross/v1", "Gross", "JPY");
var gross = scope.Bind("ROUND([単価] * [数量] * 1.1, 2)", rule, names);
var value = gross.Evaluate(new Line(123.45m, 2));
```

結果は **271.59** です。別の注文を読むときは同じ定義を再利用できます。式を解析するのは Bind のときだけです。数量と単価の取得は評価を開始するまで行いません。利用者が入力できるのは許可した項目、数値、四則演算、括弧、許可した関数です。

- 入力した式は `ROUND([unit-price] * [quantity] * 1.1, 2)` の形で保持します。表示名を「価格」に変えたり、英語に切り替えたりしても安定 ID は変わりません。同名の候補が複数ある場合は自動選択せず、入力位置と候補を返します。翻訳で長さの上限を超える場合は、再入力できるように明示的な ID の表記を試みます。ID でも収まらない場合は長さのエラーを返します。
- 比較や帳票の出力には `gross.Selected` を使えます。入力や他の計算結果も一緒に選ぶには `gross.Schema` 上で Select します。表示設定の Hidden は、式からの参照を禁止する設定にはなりません。
- 本体は単一値と計算結果を同じ評価内で保持します。数式側で型の変換、関数、表示名の解決、欠損の判定を行います。明細の計算には同じ階層の項目を指定します。計算に必要な入力だけを先に除くことはできません。

## 型と丸め

式全体の型は decimal か double に決めます。入力値の大小にかかわらず、登録した型の全範囲で精度を保てるものに限定します。

| 式の型 | 入力に使える型 |
|---|---|
| decimal | decimal、sbyte、byte、short、ushort、int、uint、long、ulong |
| double | double、Half、float、sbyte、byte、short、ushort、int、uint |

null 許容型も指定できます。null は欠損として扱い、0 と区別します。decimal と double の混在や long から double への変換は登録時に拒否します。非有限値、ゼロ除算、定義域外、桁あふれも区別します。式に記述した十進数を decimal で正確に表せないときは、意図しない丸めを防ぐために入力位置とともに精度のエラーを返します。

`ROUND(数値, 桁数)` の既定は `MidpointRounding.AwayFromZero` です。最も近い値を選び、ちょうど中間のときだけゼロから遠い方に丸めます。

| 入力 | 桁数 | 結果 |
|---|---:|---:|
| 2.5 | 0 | 3 |
| -2.5 | 0 | -3 |
| -2.4 | 0 | -2 |
| 1.125 | 2 | 1.13 |
| -1.125 | 2 | -1.13 |

桁数は decimal で 0～28、double で 0～15 です。double では 1.005 などが 2 進数で厳密な中間値にならない場合があります。10 進数の中点が重要な金額には decimal を使います。

両方の型で abs、sign、min、max、clamp、round、floor、ceiling、truncate が使えます。double では sqrt、pow、三角関数などを含む [29 関数](../src/StructuralView.Formulas/Expression.cs) が使えます。

## 設定を読み直す

計算規則 ID、入力の型と単位、項目 ID、式の演算順、丸め方、関数の版を含む情報を SHA-256 で照合します。名称、空白、不要な括弧を変えても同じ計算として復元できます。定義と選択を別々に検査し、利用者が選択していない項目を復元時に追加できないようにします。同一 ID のまま変えたアプリの取得処理は検出できません。

検証用の保存形式 1 は中点を偶数に丸めます。この候補では形式 2 を使い、形式 1 は自動復元せずに再確認を求めます。長期的な保存形式と移行の保証は未確定です。

## 検証する

`python3 eng/verify.py` で .NET 10 と 11 の両方向に保存・復元します。Linux x64 では `python3 eng/verify.py --aot` に生成・手書きスキーマの式の評価、JSON の保存・復元、比較と表示が含まれます。Reflection の経路は通常の検証で確認します。

候補の上限は式が 512 文字、入れ子 16 段、演算列 128 命令、異なる入力 32 項目、計算を含む階層は 64 項目です。
