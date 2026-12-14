# 型から直接たどる注文の項目

明細 7 の単価と小計、配送の送料を選びます。試作で [別アセンブリから実行したコード](Consumer/Program.cs) です。

```csharp
var fields = Order.Fields;
var line = fields.Lines.ByKey(7);
var selected = Order.StructureView.Select(
    fields.Shipping.Cost, line.UnitPrice, line.Subtotal);

var comparison = selected.Compare(before, after);
```

- `fields.Lines.UnitPrice` は検索条件に使う明細の項目です。読み取る明細を選ぶときは `fields.Lines.ByKey(7).UnitPrice` や `fields.Lines.All().UnitPrice` と書きます。
- `Shop.Fields.History.ByIndex(1).Lines.ByKey(7).UnitPrice` で、履歴の 2 番目の注文から明細 7 の単価を選びます。
- `Part.Fields.Children.ByKey(2).Children.All().Price` は部品 2 の直下の部品の価格を表します。この `Children` はモデル自身のプロパティです。

## 入口と定義

C# 14 の静的拡張プロパティを使うと、`partial` を付けていない注文型でも `Order.StructureView` と `Order.Fields` を使えます。生成されたクラスはモデルと同じ名前空間にあり、共有するビューと型付きの項目を保持します。利用側ではその名前空間をインポートします。

拡張プロパティは C# が呼び出し時に解決します。`typeof(Order).GetProperty("StructureView")` は null です。[Customer の例](Models/Shapes.cs) のように `partial` 型に直接静的プロパティを宣言すれば Reflection からも検出できます。入力の項目を Reflection で読む `StructureView.From<Order>("orders")` はどちらの宣言も不要です。

モデルに既に `Fields` や `StructureView` がある場合、試作では別クラスの `ReservedStructure.View` と `ReservedStructure.Fields` を使います。ほかのライブラリの同名の拡張による曖昧さや C# 14 より古い利用側の扱いは別途判断が必要です。

グループと繰り返しをたどる小さな読み取り専用構造体から、既存の型付き定義と選択処理を呼びます。型ごとに定義を共有するため、自己参照する部品の子孫を先に生成しません。`Source` は元の汎用の指定です。汎用の指定を直接使う場合、キーの型や配置の検査は実行時にも行います。自己参照の繰り返しや操作と同名の項目では、条件用の項目は `Source.Element.Field<T>("ID")` から解決できます。

## 確認すること

```sh
python3 eng/spikes/FieldAccess/verify.py
# Linux x64 で Native AOT まで実行
python3 eng/spikes/FieldAccess/verify.py --aot
```

[生成器の試作](../../../src/StructuralView.Generator/FieldAccessTrial.cs) を有効にした場合と通常の場合を別々にビルドします。比較対象は同じ [注文モデル](../../../tests/OrderExample/Order.cs) です。

1. 生成ソースの行数とバイト数、注文用に生成する公開型の数を調べます。コンパイラーが作る補助型も集計に含めます。
2. キーの型違い、キー付き一覧への位置指定、通常と再帰の一覧の範囲指定漏れを含む 4 件がコンパイルエラーになることを確認します。
3. .NET 10 のモデルを .NET 10・11 の利用側から呼び出します。通常版で保存した選択の JSON を試作で復元し、再保存した内容、比較結果、翻訳した表示を照合します。保存した選択の互換性と呼び出しコードの互換性は別に評価します。
4. 同一プロセスに通常版と試作の両方を生成します。各方式を 4 回ずつウォームアップし、実行順を交互にした 21 組を計測します。時間は 1 操作の中央値、`paired_ratio` は各組の試作時間を通常版で割った値の中央値、割当は同一スレッドの 1 操作分の中央値です。段階的コンパイルは無効です。

|測定|1 操作|1 標本の反復数|
|---|---|---:|
|path|明細 7 の単価を指定|1,024|
|select|送料・単価・小計の 3 項目を指定して Select|128|
|read|作成済みの選択で変更後の値を取得して件数を集計|256|
|compare|選択を再利用して比較し、変更件数を集計|128|

[課題と測定結果](https://github.com/Immutive/StructuralView/issues/9)
