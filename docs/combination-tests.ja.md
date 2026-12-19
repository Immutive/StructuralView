# 選択・比較・表示を組み合わせて検証する

[English](combination-tests.md) ・ [ガイド一覧](README.ja.md)

[小規模な入力の全列挙](../tests/SelectionContracts/CombinationCases.cs)では、同じ入力から期待値を直接計算し、生成・手書き・Reflection の結果をそれぞれ照合します。たとえば金額が 1 から 0 に変わった商品を「金額が 1」で検索すると、変更後だけを読むときは対象外です。比較では変更前が一致するため、同じ商品の金額の変更として残ります。

最初の検査では、小さな範囲で 26 × 26 = 676 組をすべて調べます。合格から分かるのは、この入力範囲で期待値に一致したことです。アプリ固有のキー、重複時の扱い、null の意味、実際の件数でも例を追加します。期待値を作る側でも[入力の前提](design.ja.md)をそろえてください。

## どこまで全列挙するか

商品 ID は 1 と 2 で重複はありません。各商品の金額は null、0、1 のいずれかです。一覧自体が null の場合と空の場合が各 1 通り、商品が一つなら 6 通り、二つなら並び順を含めて 18 通りあります。合計 26 通りを変更前と変更後の両方に使い、同じ入力同士も含めて 676 組を作ります。

| 選択 | 参照結果の求め方 |
|---|---|
| 全商品 | 入力順に全件を残す |
| ID が 1 | 見つからなければ欠損として 1 件返す |
| ID が 2、次に 1 | 要求順に値を返し、ツリーと画面では入力順に並べる |
| 金額が 1 | 左右どちらかの金額が 1 の商品を残す |
| 表示が「00」 | 2 桁の整数書式で「00」になる金額 0 の商品を、左右のどちらかで一致すれば残す |

一覧自体が null の場合はどの指定でも親に到達した時点で `NullAncestor` になります。存在しない ID は `Missing`、存在する商品の金額が null なら `Present` です。欠損が同じ親の位置を指す場合も `SelectionIndex` で要求を区別します。

取得した値の状態と変更の件数は別に確認します。例えば、一覧が null から空に変わると、商品の追加は 0 件ですが、一覧の位置で `Modified` が 1 件になります。両側の一覧が空なら変更は 0 件です。

一つの定義方法につき 676 組 × 5 種類で **3,380 組** です。各組で `Compare` と `CompareTrees` を調べます。期待する追加・削除・金額の変更は入力から ID で引き当て、並べ替えは左右に残った商品の相対順で判定します。追加・削除の添字は抽出前の位置です。比較相手を変えながら同じツリーを使い、単独で読んだ結果が比較の前後で変わらないことも確認します。

- 保存可能な指定では、生成した型付き指定と定義から作った動的指定の保存内容を照合し、各定義で復元します。関数による二つの条件は保存せず組み立てます。
- 比較結果の画面は左を 2 桁、右を 3 桁で表示します。元の値・位置、左右の対応、表示順、変更と表示行からの定義の逆引きを調べます。
- [計算モデルの共有](../tests/SelectionContracts/CombinationLifetime.cs)では、変換に失敗する入力を 24 回の並行処理で読み、値の取得・表示・比較を通じて同じ例外を受け取ることを確認します。同じ入力をもう一度 `Read` すると変換をやり直します。正常な別入力の結果を使った再比較では、一つの入力に対する変換を二つの項目で共有します。

## 同値のキー、逆方向と途中終了

[単価と商品コード](../tests/SelectionContracts/ComparisonOrder.cs)では、a・b・c から重複なく選んだ順列 16 通りと、A・B・C の 16 通りを比較します。明細のキーでは大文字と小文字を同じとみなし、値としてのコードには表記の違いを残します。変更前の単価は先頭から 0、1、null、変更後は 1、2、null です。

全体、全単価、キー A の単価、単価 1 の条件で絞った単価の 4 通りを、生成・手書き・Reflection で確認します。各ランタイムで 3,072 組です。期待する変更の順序、値、位置、残ったキーの相対順を入力から計算し、直接の比較、取得済みのツリーの比較と逆方向の比較に対応させます。`StructurePath` と、実際に使われたキーの表記をそれぞれ確認します。`VisitChanges` は各停止位置と、停止せずに完了する場合を合わせて 9,930 回実行します。

## 並べ替えの可視性と表の内容

[表示順の検査](../tests/DisplayContracts/DisplayTree.cs)と[左右に見える明細からの判定](../tests/DisplayContracts/DisplayOrder.cs)では、三つの明細の部分順列を左右で組み合わせ、どちらを優先しても片側にしかない明細が正しい位置に入ることを確認します。並べ替えの 5 通りには、左右で表示する明細をそれぞれ 8 通りずつ指定し、全体表示と差分だけの表示を試します。定義方法ごとに表示順 512 組、可視性 640 組です。

例えば 1・2・3 から 1・3・2 への並べ替えで、左側だけで 1 を隠すと、2 と 3 の逆転は見えますがすべての明細は見えません。変更は `PartiallyVisible` になります。両側で 2 を隠すと、1 と 3 の相対順は変わらないので `Hidden` です。いずれも元の並べ替えは 1 件です。

- [表示と再出力](../tests/DisplayContracts/DisplayReevaluation.cs)では、キーや値で選択しても再表示や出力で一覧を読み直さないこと、継承やジェネリック型を使った項目で表示言語を戻せることを調べます。
- [HTML の検査](../tests/RenderContracts/TableContent.cs)では、生成と Reflection、左右の辞書の表示、7 種類の配置、値を一つの欄にまとめるかどうか、優先する側の計 224 組を調べます。断片を XML として解析し、列数、見出しの `scope`、改行、特殊文字、変更した行と左右の値を照合します。[片側または両側の金額を隠した表](display.ja.md#横持ちの欄が空くとき)では Markdown と HTML の欄を照合します。

## 二つの枝から同じ宣言に戻る場合

[再帰する比較規則の検査](../tests/ExtensionScopes/ContractMatrix.cs)では、部品の `Code` を大文字・小文字の区別あり、なしの 2 通りで比較します。親、子 2 か所、孫 4 か所、さらにその先で使う宣言の計 8 か所に有効な規則を独立に決め、宣言と異なる箇所だけ上書きします。

256 通りの定義を一度 JSON に保存し、復元後に変更前後 **65,536 組** を照合します。期待する変更は、両者の 8 か所の規則から直接求めます。変更のない配置が報告されないこと、上書きした配置と共有する宣言に漏れがないこと、変更前後の比較 ID が正しいことを検査します。同じ宣言の組を経由する変更は最初の経路で代表されます。[再帰先の比較規則を確かめる](restart.ja.md#再帰先の比較規則を確かめる)

## 関連する検査

| 対象 | 実行する検査 |
|---|---|
| 共有する定義、再帰、計算項目、再入、キーの重複と例外 | [追加先](../tests/ExtensionScopes/Program.cs)、[並行取得](../tests/ExtensionScopes/ScopeRegressions.cs)、[入力変換の区別](../tests/TypedPricing/TypedViews.cs) |
| 通常の辞書と順序付き辞書、集合、値の比較規則 | [残存キーの相対順、実装の差し替え、キーだけの選択](../tests/ChangeReuse/CollectionSemantics.cs) |
| 型の境界値、null、空文字列、無限大、未定義の列挙値 | [モデルから求めた 55 項目の位置・宣言型・値を、選択の復元後や訪問時にも照合](../tests/ChangeReuse/ScalarLimits.cs) |
| 32 ビット整数の最小値と最大値、連続するキーと離れたキー | [追加・削除の位置、並べ替え、保存したキーの検索](../tests/ChangeReuse/SparseKeys.cs)、[欠番と重複、独自の照合規則、初回の並行検索](../tests/StructuralView.EngineRegression/IntegerKeys.cs) |
| 同一参照の比較と片側だけを残したときの入力の寿命 | [条件の有無、差分の列挙前・途中・完了後、値と例外の共有](../tests/ChangeReuse/SnapshotSharing.cs) |
| 入力の列挙子、離れた要素の並行取得、読み込みを解除できる型 | [例外時の解放、未指定の値を取得しないこと、比較と描画の後の型の回収](../tests/ChangeReuse/EvaluationLifetime.cs) |
| 遅延評価に使う内部リスト | [論理長が `int.MaxValue` の場合の位置、再入、値と例外の共有、全要素の評価後に取得関数を解放すること](../tests/StructuralView.EngineRegression/DeferredStorage.cs) |
| 辞書・集合の照合規則、辞書キーの単独選択、多次元配列、位置照合 | [実際のキーと比較器](../tests/StructuralView.ViewKeys/CollectionKeys.cs)、[キーと座標](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs)、[位置からの再検索](../tests/ChangeReuse/TreeNavigation.cs) |
| 複数の欠損、定義が変わった後の復元、表示名が同じ項目の逆引き | [選び直す項目の特定](../tests/SelectionContracts/SelectionScreen.cs)、[追加した列の識別](../tests/SelectionContracts/StoredColumns.cs) |
| 同じ表示になる異なる値、左右別の投影、非表示、出力の再利用 | [価格の状態](../tests/TypedPricing/PriceRecovery.cs)、[変更と表示の対応](../tests/DisplayContracts/DisplayChanges.cs)、[比較表の出力](../tests/RenderContracts/ComparisonLayout.cs) |
| 条件判定の失敗、異なる相手との再比較、比較関数の失敗 | [ツリーの再利用](../tests/ChangeReuse/ReuseBoundaries.cs)、[エンジンの回帰検査](../tests/StructuralView.EngineRegression/Program.cs) |
| デバッガ用のプレビュー | [表示属性の検査](../tests/StructuralView.EngineRegression/DebuggerPreview.cs)では内部型の表示属性が参照するプロパティを読み、遅延評価、利用者の書式・翻訳・文字列化・比較を実行せず、長い文字列や経路を短縮することを確認します。IDE の操作は含みません。 |

## 再現手順

[検証環境](verification.ja.md)を用意し、リポジトリのルートで実行します。選択の組み合わせは `SelectionContracts`、表示順と可視性は `DisplayContracts`、出力した表の内容は `RenderContracts` で個別に再現できます。Windows と Linux の通常の .NET では、各バージョンで商品 ID が 1 と 2 の検査を 3 経路で計 **10,140 組** 確認し、同値のキーと表示・出力の検査も実行します。デバッガ用の検査も両方で実行します。

```sh
dotnet run --project tests/ChangeReuse -c Release -f net10.0
dotnet run --project tests/ChangeReuse -c Release -f net11.0
dotnet run --project tests/SelectionContracts -c Release -f net10.0
dotnet run --project tests/SelectionContracts -c Release -f net11.0
dotnet run --project tests/ExtensionScopes -c Release -f net10.0
dotnet run --project tests/ExtensionScopes -c Release -f net11.0
dotnet run --project tests/DisplayContracts -c Release -f net10.0
dotnet run --project tests/DisplayContracts -c Release -f net11.0
dotnet run --project tests/RenderContracts -c Release -f net10.0
dotnet run --project tests/RenderContracts -c Release -f net11.0
dotnet run --project tests/StructuralView.EngineRegression -c Release -f net10.0
dotnet run --project tests/StructuralView.EngineRegression -c Release -f net11.0
```

全列挙の比較で失敗すると、定義方法、選択の種類、変更前と変更後の入力番号を表示します。番号は `CombinationCases.Inputs()` の 0 始まりの列挙順です。乱数は使いません。

Linux x64 の Native AOT では [AotSmoke](../tests/StructuralView.AotSmoke/Program.cs) から商品 ID が 1 と 2 の検査を実行します。生成と手書きで計 **6,760 組** を調べます。Reflection で定義を作る処理と、デバッガの表示属性を取得する処理は通常の .NET で確認します。

```sh
python3 eng/verify.py --aot
```

[CI の実行環境](../.github/workflows/verify.yml)では Windows・Linux の通常検査に `python eng/verify.py` を使います。関連するプロジェクトは実行形式なので、`dotnet test` だけでは起動しません。

この範囲を超える条件は[生成した入力とテストを通り抜ける変異](quality.ja.md)で調べます。
