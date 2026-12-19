# 利用場面と回帰テスト

[English](use-cases.md) ・ [ガイド一覧](README.ja.md)

[公開型](public-types.ja.md)からも探せます。図と同じ結果を確かめるには、[照合方法](keys.ja.md)の例 48 と[表示と比較](display.ja.md)の例 49 で単価を 50 にします。

どの業務に役立つかを確認するには、[採用目的と利用例の対応](design.ja.md#業務上の課題と採用目的)と[ライブラリとアプリの責務](design.ja.md#ライブラリとアプリの責務)を参照してください。

## 例を実行する

サイトでは表の番号を押すと Playground で C# を実行できます。[例 17](https://immutive.github.io/StructuralView/ja/playground/?case=17) で単価を 25 に変えると、明細 7 だけが 25 になり、前後の 2 件は欠損のままです。[ソースコード](../site/Scenarios/Case17.cs)と同じ処理をリポジトリのルートから実行できます。

```sh
dotnet run --project site/RunExamples -c Release -f net10.0 -- 17 25
```

最初の引数は例の番号、次の引数は 1〜99 の入力値です。各例では一つの判断に絞っています。右端のリンクから、Reflection、診断、パッケージの導入などを含めて詳しく検査するコードに移れます。[複数の操作を組み合わせて試す](workflows.ja.md)

初めて使う場合は[パッケージだけで明細を比較する例](package-usage.ja.md)から始めてください。以下の表は、特定の動作を確かめたいときに、モデルと検査を含むコードを探すための索引です。

たとえば 17 の [`CheckRequestedRows`](../tests/SelectionContracts/Program.cs) は、単価を明細 ID 10、7、9 の順に要求します。変更前の注文にあるのはこのうち ID 7 だけで、結果は順に欠損、100、欠損です。リポジトリのルートから次のコマンドを実行すると、17 を含むプロジェクト全体を検査します。

```sh
dotnet run --project tests/SelectionContracts -c Release -f net10.0
```

.NET 11 では `-f net11.0` を指定します。ほかの C# 例も、リンク先のファイルを含むプロジェクトを指定してください。39 の Python スクリプトはパッケージを使い、[モデルとアプリを別プロジェクトにする手順](../skills/structuralview/SKILL.ja.md)を検査します。[全体の検証手順](verification.ja.md)

## 実装中に困ったら

- **同じ位置で複数の単価が欠損する**　17 の例で明細 10 と 9 はどちらも `Lines` までしかたどれません。どの指定から来た値かを区別するには [`CheckOrigins`](../tests/SelectionContracts/SelectionScreen.cs) で `SelectionIndex` を確認してください。`All()` のように一つの指定から複数の値が得られる場合にも使えます。
- **保存した選択を復元できない**　25 の [`FindProblems`](../tests/SelectionContracts/SelectionScreen.cs) は入力を読まずに、復元時のエラーと[定義の変更](restart.ja.md)を照合します。4 件の設定のうち 1、3、4 番目の不備を設定順に返します。

## 利用場面の一覧

まず「何を判断したいか」で行を選びます。例えば値引きの承認担当は単価だけを確認し、監査担当は送料の変更も追います（例 49）。番号から実行例、API 名から手順、右端から回帰テストを開けます。[設計理由](design.ja.md)では同じ例番号から関連する判断を確認できます。テストの入力条件は Playground と異なる場合があります。

| 番号 | 達成したいこと | 確認する結果と API の解説 | 回帰テスト |
|---|---|---|---|
| 01 | 在庫と配送条件を同じモデルから読み取る | 矩形配列、Flags、相互再帰を生成と Reflection で確認する · [`ByCoordinate`](generated-shapes.ja.md#矩形配列の場合) | [Program](../tests/StructuralView.GeneratorTests/Program.cs) |
| 02 | 仕入先の型を変えずにロット別の在庫を追う | 型を変更せずに対象メンバーや要素の扱いを宣言する · [`Define`](schema-sources.ja.md#手元の型に合う方法を選ぶ) | [TypeRules](../tests/TypedPricing/TypeRules.cs) |
| 03 | 数量に変更がないときは保存を省く | `HasChanges` は差分の有無と一致する · [`HasChanges`](selection.ja.md#結果を取り出す) | [CheckCaching](../tests/SelectionContracts/Program.cs) |
| 04 | 箱の集計を必要な件数で打ち切る | `VisitValues` と `VisitChanges` は途中で停止できる · [`VisitChanges`](selection.ja.md#変更を一度だけ処理する) | [ArrayVisits](../tests/SelectionContracts/ArrayVisits.cs) |
| 05 | 同じ基準価格で複数の値引きを監査する | 同じ定義の `Read` 同士で値と失敗を再利用し、別の定義で読んだツリーや比較結果の片側を拒否する · [`CompareTrees`](selection.ja.md#先に読み取った結果と比較する) | [TreeReuse](../tests/ChangeReuse/TreeReuse.cs) |
| 06 | 価格の変更を全体で示すか内訳で示すかを決める | 属性で単一値と構造の扱いを選ぶ · [`StructureSchemaScalar`](type-rules.ja.md#宣言型の既定とメンバーごとの例外) | [Program](../tests/StructuralView.GeneratorTests/Program.cs) |
| 07 | 封印コードの大文字と小文字だけは区別する | 型の既定を項目ごとに上書きしても他の項目に波及しない · [`WithComparer`](views.ja.md#属性が一つもないモデルを使う) | [TypeRules](../tests/TypedPricing/TypeRules.cs) |
| 08 | 指定した明細の単価・数量・小計を確認する | `Read` の `Values` から指定した値を得る · [`Read`](selection.ja.md#結果を取り出す) | [CheckOrders](../tests/SelectionContracts/Program.cs) |
| 09 | 絞り込み後も明細が元の何番目から移ったかを追う | 元の位置と並べ替え前後の順序を区別する · [`GetCounterpart`](display.ja.md#自作の画面に表示する) | [TreeNavigation](../tests/ChangeReuse/TreeNavigation.cs) |
| 10 | キーの表記が違っても同じ棚に戻る | 相対パスを組み立てて部分ツリーを探す · [`RelativeTo`](tree.ja.md#一つの要素を起点に値を探す) | [TreeNavigation](../tests/ChangeReuse/TreeNavigation.cs) |
| 11 | 翻訳した商品表示から元の明細を特定する | 表示用の識別子を変えても比較キーと元の位置をたどれる · [`GetSourcePath`](collection-display.ja.md) | [CollectionDisplay](../tests/DisplayContracts/CollectionDisplay.cs) |
| 12 | 送料の移動後も以前の列設定を使う | 固定 ID の項目を再取得し、重複は拒否する · [`WithFieldId`](stable-ids.ja.md#保存から復元まで) | [StableIds](../tests/SelectionContracts/StableIds.cs) |
| 13 | 必要な住所にだけ料金を追加する | 宣言型、共有した定義、特定の配置を区別する · [`ExtendShared`](bulk-pricing.ja.md) | [Program](../tests/ExtensionScopes/Program.cs) |
| 14 | 同じ番号の部品と作業の金額を混同しない | 同じキーでも配置別に変換し、同じ配置の計算項目で変換を共有する · [`ExtendAll`](extensions.ja.md#単一値を一括で追加する) | [BulkPricing](../tests/ExtensionScopes/BulkPricing.cs) |
| 15 | 選んだ明細だけの金額を計算する | ルートと明細に計算を追加し、対象外の計算は実行しない · [`Extend`](extensions.ja.md#二つの-get-が決めること) | [Program](../tests/TypedPricing/Program.cs) |
| 16 | 画面で選んだ小計をコードと同じ条件で取得する | 合成後の項目を探索して選び、型付きの指定と結果を照合する · [`GetSelection`](selection.ja.md#項目を画面で選ぶ) | [TypedViews](../tests/TypedPricing/TypedViews.cs) |
| 17 | 欠けた明細があっても単価を依頼順に並べる | `Select` で選んだ単価をキーで特定し、欠損を含めて指定順に取得する · [`ByKey`](keys.ja.md#取得件数が変わる指定を画面の行に戻す) | [CheckRequestedRows](../tests/SelectionContracts/Program.cs) |
| 18 | 正確な価格と丸めた表示で検索を使い分ける | 値による絞り込みと表示後の文字列による絞り込みを使い分ける · [`WhereDisplayValue`](display.ja.md#表示文字列で要素を探す) | [PriceRecovery](../tests/TypedPricing/PriceRecovery.cs) |
| 19 | 保存した棚と配置図の同じ場所を再び開く | 辞書のキーと値、矩形配列の座標を区別して復元する · [`ByCoordinate`](keys.ja.md#矩形配列のセルを座標で選ぶ) | [MapAndCoordinate](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs) |
| 20 | 数量が未入力なのか明細がないのか見分ける | 取得した null、親が null、要素なしを分ける · [`StructureValueStatus`](tree.ja.md#各ノードを出力する) | [CheckStates](../tests/SelectionContracts/Program.cs) |
| 21 | 同じ表示でも金額と代替文字を区別する | 元の値を保ち、数値と代替文字、取得不能、エラーを扱う · [`WithVariant`](type-rules.ja.md#独自の状態型のまま比較表示する) | [StatefulPrices](../tests/TypedPricing/StatefulPrices.cs) |
| 22 | 取込エラーから回復した商品だけを再確認する | 同じ表示でも取込エラーから通常値に戻った商品だけを選ぶ · [`WhereDisplayValue`](price-recovery.ja.md#検索と回復の判定を分ける) | [PriceRecovery](../tests/TypedPricing/PriceRecovery.cs) |
| 23 | 保存した列を再利用し、削除された項目に気付く | 設定の順序とキーを保ち、不一致を検出する · [`SaveSelection`](keys.ja.md#保存した選択を復元する) | [Program](../tests/SelectionContracts/Program.cs) |
| 24 | DB に保存した箱の指定を復元し、規則の変更を検出する | 入れ子の要素指定を分解し、順序、照合規則、キーを照合して再構成する · [`ExportSelection`](selection-parts.ja.md#保存する列) | [SelectionParts](../tests/SelectionContracts/SelectionParts.cs) |
| 25 | 設定を修正する箇所を一度に知らせる | 不備を元の設定の番号に対応付ける · [`RestoreSelection`](keys.ja.md#設定画面で無効な指定をまとめて知らせる) | [SelectionScreen](../tests/SelectionContracts/SelectionScreen.cs) |
| 26 | 見積書から請求書へ移した送料を同じ項目として追う | 移動した項目を削除と追加に分けず、同じ ID の変更として検出する · [`ExportStructure`](restart.ja.md#アプリの更新で定義が変わったら) | [StableIds](../tests/SelectionContracts/StableIds.cs) |
| 27 | 単価改訂後も同じ部品の金額を取得する | 規則を再登録し、改訂を検出して選択を引き継ぐ · [`ExtendAll`](restart.ja.md#再帰する型の計算を再登録する) | [Reopen](../tests/ExtensionScopes/Reopen.cs) |
| 28 | 見積書と社内画面で送料の見せ方を変える | モデルで宣言した既定値と画面固有の設定を照合する · [`WithMember`](display-defaults.ja.md#表示上の階層と順序を変える) | [DisplayDefaults](../tests/DisplayContracts/DisplayDefaults.cs) |
| 29 | 左右で階層が違っても同じ送料の変更を追う | 左右に異なるスタイルを適用しても比較結果を保つ · [`GetCounterpart`](display.ja.md#左右で順序や階層を変える) | [DisplayTree](../tests/DisplayContracts/DisplayTree.cs) |
| 30 | 追加明細の各項目を別々の変更として数えない | 表示位置から元の値、直接の変更と関連する変更をたどる · [`GetSourceNode`](selection.ja.md#変更や表示行から項目の定義を調べる) | [DisplayTree](../tests/DisplayContracts/DisplayTree.cs) |
| 31 | 画面に一部しか出ない変更も集計する | 片側が隠れた場合を含めて左右の表示を照合する · [`GetCounterpart`](display.ja.md#変更を一件ずつ調べる) | [DisplayTree](../tests/DisplayContracts/DisplayTree.cs) |
| 32 | 言語や数値書式を変えても変更判定を保つ | 比較済みの値を複数の言語や数値書式で表示する · [`ForDisplay`](display.ja.md#表示言語と数値書式) | [Program](../tests/DisplayContracts/Program.cs) |
| 33 | 画面を開く前に翻訳の不足を見つける | 入力を取得する前に不足している翻訳を見つける · [`GetMissingTranslations`](display-defaults.ja.md#不足の検査と表示時の補完) | [DisplayDefaults](../tests/DisplayContracts/DisplayDefaults.cs) |
| 34 | 単価を取り直さず複数の精度で表示する | 同じ入力の再表示で値を取り直さない · [`ForDisplay`](rendering.ja.md#画面に表示した内容を再利用する) | [DisplayTree](../tests/DisplayContracts/DisplayTree.cs) |
| 35 | 保存した帳票と画面用の文字列を一致させる | Markdown・HTML・JSON・XML の文字列と書き込み結果を照合する · [`WriteJson`](rendering.ja.md#表示したレポートを-jsonxml-に出力する) | [Program](../tests/RenderContracts/Program.cs) |
| 36 | 同じ変更を要約版と詳細版で共有する | 出力順や展開の深さを変え、表示済みの内容を再利用する · [`RenderMarkdown`](rendering.ja.md#縦持ちと横持ちの表を見比べる) | [ComparisonLayout](../tests/RenderContracts/ComparisonLayout.cs) |
| 37 | 丸めると同額に見える単価の差を説明する | 表示言語や差分に合わせて見出しと注記を確認する · [`WithPath`](rendering.ja.md#表の文言を翻訳する) | [ComparisonLayout](../tests/RenderContracts/ComparisonLayout.cs) |
| 38 | 配列の先頭の変更だけを確認して処理を終える | 全件の走査と途中終了で値や変更の順序を保つ · [`VisitValues`](selection.ja.md#変更を一度だけ処理する) | [ArrayVisits](../tests/SelectionContracts/ArrayVisits.cs) |
| 39 | 別プロジェクトからも並べ替え後の明細を追う | 実パッケージを使ってモデルと利用側を別々に構築して実行する · [`ByKey`](../skills/structuralview/SKILL.ja.md) | [verify_usage](../eng/verify_usage.py) |
| 40 | 配送先を改訂しても元の注文と請求先を保つ | 同じ住所を二か所に置き、一部を共有した改訂後も元の値を読める · [`CompareTrees`](design.ja.md#入力の不変性) | [ImmutableInputs](../tests/ChangeReuse/ImmutableInputs.cs) |
| 41 | データが届く前に箱の項目を選び、後で数量を読む | 二重の繰り返しで定義と実要素を分け、入力なしで項目と祖先をたどれる · [`GetDescendants`](views.ja.md#繰り返しの中をたどる) | [CheckLogicalTree](../tests/SelectionContracts/Program.cs) |
| 42 | キーの大文字と小文字が変わっても価格を比較する | 直接比較、再比較、左右の反転と全停止位置での通知を検査する · [`WithKey`](keys.ja.md#表記の違うコードを照合する) | [ComparisonOrder](../tests/SelectionContracts/ComparisonOrder.cs) |
| 43 | 明細を隠したときに並べ替えが見えるか確かめる | 左右に見える明細から優先順と可視性を判定する · [`ForDisplay`](display.ja.md#自作の画面に表示する) | [DisplayOrder](../tests/DisplayContracts/DisplayOrder.cs) |
| 44 | HTML の価格表で変更行と商品キーを照合する | 辞書の表示方法と表の配置ごとに見出し、セル、変更行を照合する · [`RenderHtml`](rendering.ja.md#一つの比較から-markdown-と-html-を作る) | [TableContent](../tests/RenderContracts/TableContent.cs) |
| 45 | 表の空欄が未表示か欠損かを見分ける | 未投影、非表示、欠損、null、空文字列を区別する · [`RenderMarkdown`](display.ja.md#横持ちの欄が空くとき) | [TableContent](../tests/RenderContracts/TableContent.cs) |
| 46 | 配送条件を組み合わせても追跡指定を復元する | 通常の列挙値とビット集合を分け、符号ビット、複合値、別名、未定義値と保存の範囲を確認する · [`All`](generated-shapes.ja.md#フラグごとの変更を調べる) | [FlagSelections](../tests/StructuralView.ViewKeys/FlagSelections.cs) |
| 47 | 同じ商品を複数回量っても明細ごとに記録を追う | 商品番号から明細番号へ選び直し、同じ表示の状態変化と再計量を追う · [`RestoreSelection`](restart.ja.md#更新時に規則と項目-id-を点検する) | [OrderWeights](../tests/SelectionContracts/OrderWeights.cs) |
| 48 | 並べ替え後も同じ明細と先頭の明細を区別する | 並べ替えた後、ID 7 は明細 7、先頭は明細 8 を指す。単価が同じ場合も ID を確認する · [`ByIndex`](keys.ja.md#一覧の照合方法を決める) | [GuideChoices](../tests/DisplayContracts/GuideChoices.cs) |
| 49 | 値引きの確認に単価だけを表示し、送料の変更も監査に残す | 単価だけを比較すると変更は 1 件。比較後に送料を隠すと変更は 2 件で、うち 1 件が非表示 · [`ForDisplay`](display.ja.md#比較から外すか表示だけで隠すか) | [GuideChoices](../tests/DisplayContracts/GuideChoices.cs) |
| 50 | 不変モデルの時間範囲を検証する | 終了が20のとき、開始7は正常、開始33では両端が同じエラーの対象になる。 · [`Validate`](design.ja.md#時間範囲を検証する) | [Validation](../tests/ValidationContracts/Program.cs) |

## 適用範囲

01〜39 は[最初の一覧](https://github.com/Immutive/StructuralView/issues/87)と同じ番号です。40・41 は[設計の前提](design.ja.md)、42〜45 は比較から出力までの組み合わせ、46・47 は列挙値と設定移行を扱います。48・49 はガイドの図を再現します。

- 矩形配列、Flags、相互再帰は[生成してコンパイルするモデルと選択式](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs)も参照してください。
- 異なる型や単位は、[共通の定義に変換する例](../tests/ChangeReuse/CommonOrder.cs)のようにアプリで合わせます。比較時に名前から変換方法を決めることはできません。
- 計算や絞り込みの関数はアプリで登録します。保存対象は定義の照合に必要な情報と選択です。[再起動時の扱い](restart.ja.md)
- 生成、手書き、Reflection で同じ操作ができる範囲では、同一入力で値、差分、保存と復元の結果を照合します。利用場面の実行だけで、すべての入力や性能を保証することはできません。[組合せテスト](combination-tests.ja.md)・[性能の測定](../benchmarks/README.ja.md)

複数の操作を一つのアプリで組み合わせる場合は[実務例](workflows.ja.md)を開いてください。

[不変の出荷データの編集](design.ja.md) では別アセンブリにモデルを定義します。EditingContracts でプログラムからの変更、取消、保存を検証します。

Playground で[抽出した表を編集](design.ja.md)できます。先頭の商品に 8 と 2 を貼り付けると両方のセルが元のまま残ります。7 と 2 で再試行すると詳細と合計が連動します。

[生成した出荷編集画面](design.ja.md)で単価に 1e- を入力し、言語・配置・入力部品を変更します。未完成の入力を保持したまま、エラー一覧から対象へ移動できます。

[Windows Playground](../examples/DesktopPlayground/Program.cs) は出荷データの単価 5 を WinForms で 12 に変更し、WPF で 5 に戻します。プログラムから 9 に変更して保存すると、次の取消では 9 に戻ります。Windows で次のコマンドを実行します。自動検査には末尾に ` -- --check` を付けます。

```shell
dotnet run --project examples/DesktopPlayground -c Release
```

同じ例で単価と数量を 2 行分選択します。WPF から 12 と 3、8 と 4 を貼り付けると、WinForms の先頭行の金額は 36 になります。最後の 4 を x に変えて貼り付けると、どのセルも更新されません。[Windows の表で範囲を編集する](design.ja.md#windows-の表で範囲を編集する)

[配送先のグループ列](design.ja.md#グループ列から詳細を開く)で Tokyo · HQ を開き、階を 2 から 4 に変更します。要約の市区と拠点が同じでも変更が 1 件表示されます。注文 7 を末尾に移動しても、開いているのは注文 7 の配送先です。

[全ページの抽出結果を共有](design.ja.md#抽出した行を複数の画面で使う)します。単価の高い順に並べ、注文 8 と 7 の単価に 5 と 30 を貼り付けると、注文 7 が先頭に移り、合計は 40 になります。

[荷物 1 万件の例](../site/Playground/GeneratedEditorDemo.razor)で「単価 5001 以上を降順で表示」を選び、先頭 2 行の単価に 31 と 42 を貼り付けます。両方とも表から外れます。追跡中の荷物 10000 の数量を 1 増やすと小計は 62 です。読み取り専用にすると、表と追跡欄の編集、保存が止まります。解除後、変更確認で 3 件の変更を確認し、レポートを出力できます。保存失敗の再現を解除して再試行すると、次の取消で小計が 62 に戻ります。保存先はページ内のメモリです。
