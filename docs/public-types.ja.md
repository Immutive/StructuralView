# 公開型と利用場面

[English](public-types.md) ・ [ガイド一覧](README.ja.md)

**メンバーの仕様を知りたい場合**は次の API 索引で使用例を探し、[利用中のパッケージ](distribution.ja.md)に付属する XML ドキュメントでシグネチャと契約を確認します。**実装方法を決めたい場合**は[利用場面と期待結果](use-cases.ja.md)から選びます。複数の型が並ぶ行の番号は、そのグループの利用例を示します。

[Playground の API 索引](https://immutive.github.io/StructuralView/ja/docs/public-types/)でオーバーロード、プロパティ、属性、列挙値を探せます。例えば `StructureChangeKind.Reordered` で検索して `changes` を開き、運転手向けの表と事務所だけが確認するメモを見比べてください。番号を選ぶとブラウザーで C# が動きます。名前を選ぶと [.NET で結果を記録した実務例](workflows.ja.md)のソースと実行コマンドを確認できます。[実行例やテストからの呼び出し](../eng/ApiUsage/README.ja.md)も調べられます。

型名でこのページを検索し、表の番号から[利用場面と実行例](use-cases.ja.md)を参照してください。例えば、`StructureDisplayComparison` を使っている場合、表示位置から変更を調べるには [30 の表示ツリー](../tests/DisplayContracts/DisplayTree.cs)、並べ替えた明細の一部だけが見えるときは [43 の表示順](../tests/DisplayContracts/DisplayOrder.cs) を確認します。

目的から探す場合は、[項目の選択](selection.ja.md)、[選択の保存と復元](restart.ja.md)、[表示と検索](display.ja.md)、[表の出力](rendering.ja.md) も参照してください。

表の後で、[項目を選んで結果を識別する方法](#項目を選び結果を識別する)と[矩形配列の型に ID を割り当てる方法](#矩形配列の型に-id-を割り当てる)を紹介します。

表は `Immutive.StructuralView` の公開型を主な操作ごとに一度ずつ掲載します。`<>` と `<,>` は型引数が一つと二つの型を区別します。生成器がモデル側に追加する型・診断は[別アセンブリの利用と互換性の検査](compatibility.ja.md)で扱います。

操作の代表例は、定義の [`Define` と `From`](schema-sources.ja.md)、選択・評価・比較の [`Select`、`Read`、`Compare`](selection.ja.md)、表示の [`ForDisplay`](display.ja.md)、出力の [`RenderMarkdown`、`WriteJson`](rendering.ja.md) です。

| 操作 | 利用場面 | 公開型 |
|---|---|---|
| 定義 | 01・39・46・50 | `GenerateStructureSchemaAttribute`、`StructureFlags`、`StructureGrid<,>` |
| 定義 | 01・06 | `StructureSchemaIgnoreAttribute`、`StructureSchemaKeyAttribute`、`StructureSchemaMemberIdAttribute`、`StructureSchemaScalarAttribute`、`StructureSchemaStructureAttribute` |
| 定義 | 02・07 | `StructureRules`、`StructureTypeRules<>`、`StructureMemberRules<,>`、`StructureElementRules<,>` |
| 定義 | 13・15・39 | `StructureSchema`、`StructureSchema<>`、`StructureBuilder<>` |
| 定義 | 13・14・15 | `StructureDeclaration<>`、`StructureAddedField<>`、`StructureAddedField<,>`、`StructureScalarBuilder<>`、`StructureViewFields<,>` |
| 定義 | 12・16・41 | `StructureFieldInfo`、`StructureFieldReference`、`StructureFieldKind`、`StructureRepeatKind` |
| 定義 | 12・26・27 | `StructureFieldContract`、`StructureDefinitionField`、`StructureDefinitionSnapshot`、`StructureDefinitionChangeKind`、`StructureDefinitionDifference` |
| 選択 | 16・17・18・19・48 | `StructureField<,>`、`StructureGroup<,>`、`StructureRepeat<,>`、`StructureSelection<>`、`StructureElementSelection<,>`、`StructureElementSelector` |
| 選択 | 23・24 | `StructureSelectionElement`、`StructureSelectionField`、`StructureSelectionKey`、`StructureSelectionKind`、`StructureSelectionParts` |
| 選択 | 25 | `StructureSelectionError`、`StructureSelectionRestoreException` |
| 評価 | 08・20 | `StructureValue`、`StructureValueStatus` |
| 評価 | 21・22・47 | `StructureReportValue<>`、`StructureReportValue<>.Error`、`StructureReportValue<>.Text`、`StructureReportValue<>.Unavailable`、`StructureReportValue<>.Value` |
| 評価 | 08・09・40・41 | `StructureTree`、`StructureNode`、`StructureNodeKind`、`StructureGroupKind` |
| 評価 | 09・10・11 | `StructurePath`、`StructurePathSegment`、`StructurePathSegmentKind` |
| 比較 | 03・05・09・42 | `StructureComparison`、`StructureChange`、`StructureChangeKind`、`StructureCollectionPolicyChange` |
| 比較 | 04・38・42 | `IStructureChangeVisitor`、`IStructureValueVisitor`、`StructureVisitPath` |
| 表示 | 11・28 | `StructureDisplayAttribute`、`StructureDisplayNameAttribute`、`StructureDisplayOrderAttribute`、`StructureDisplayKey`、`StructureCollectionDisplay` |
| 表示 | 28・33 | `StructureDisplayResourceAttribute`、`StructureDisplayResourceKeyAttribute`、`StructureResourceKey` |
| 表示 | 29・32・34 | `StructureStyle`、`StructureItemStyle`、`StructureSide` |
| 表示 | 29・30・31・43・49 | `StructureDisplayTree`、`StructureDisplayNode`、`StructureDisplayRole`、`StructureDisplayComparison`、`StructureDisplayChange`、`StructureChangeVisibility` |
| 出力 | 35・36・44 | `StructureLayout`、`StructureLayout.Flat`、`StructureLayout.Grouped`、`StructureLayout.Tree`、`StructureTableShape` |
| 出力 | 36・37・44・45 | `StructureComparisonOrder`、`StructureLabels` |

[通常の検証](verification.ja.md)では今回のパッケージを参照するアプリから `GetExportedTypes()` を呼び、型の追加、削除、重複と、対応する利用場面の抜けを検出します。一つの行で扱う型は、記載した利用場面のいずれかに関係します。表と実行記録だけでは個別のメソッドやすべての入力条件に対する検査の妥当性までは判定できません。

## 項目を選び、結果を識別する

- コードで項目が決まるときは、[注文の生成例](selection.ja.md#注文のツリーから選ぶ)のように型付きの項目を使います。キーの型の誤りや、[別の一覧の項目を使った条件](filters.ja.md)はコンパイル時に分かります。[画面で項目を選ぶ](selection.ja.md#項目を画面で選ぶ)ときは 開発版の `StructureFieldInfo.Reference` でスキーマ ID と項目 ID をまとめて保持できます。入力したキーは宣言された `KeyType` に変換してから `StructureElementSelector.ByKey` に渡します。
- [論理位置](tree.ja.md#明細を起点に単価を探す)は、キーの照合規則を使う `StructurePath.Equals` で比較します。パスの `==` や、経路要素・ノード・変更の `Equals` は参照を比較します。文字列では添字の 7 と整数キーの 7 がどちらも `[7]` と表示されることがあります。
- [辞書](keys.ja.md#辞書のキーを選んで商品の増減を調べる)では `Key("A")` でキーを、`ByKey("A")` でその値を選びます。価格表のキーと価格は同じ位置にあり、取得できたときは `StructureValue.IsMapKey` でキーを識別できます。該当する商品がないときは両方とも `Missing` で、位置も同じ親までです。[価格表の例](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs)のように `SelectionIndex` で元の指定と対応付けます。
- [フラグ](generated-shapes.ja.md#配送オプションの変更)では、すべての有効なビットを選ぶ `All()` を保存できます。[列挙値で個別のビットを選ぶ指定](keys.ja.md)も保存できます。

## 矩形配列の型に ID を割り当てる

`ExportStructure` で定義を保存するときは、異なる CLR 型にそれぞれ固有の固定 ID を割り当てます。型引数だけが違うと `Type.Name` が同じになることがあります。[`CheckGridTypeIds`](../tests/StructuralView.ViewKeys/MapAndCoordinate.cs) の在庫表 `int[,]` には三つの ID が必要です。アプリは数量を `int`、座標を `IReadOnlyList<int>`、各次元の下限と長さを `IReadOnlyList<(int LowerBound, int Length)>` で識別し、順に `quantity`、`coordinate`、`shape` を割り当てます。

この割り当てはこのモデル専用です。同じインターフェイスを実装する型がほかにもあれば、別の ID を割り当ててください。実行例では保存した定義を生成・手書き・Reflection の三つの定義と照合し、選択を復元して座標 `(0, 1)` の数量 6 を取得します。

更新後も同じ契約で使えるかは[版ごとの変更点](compatibility.ja.md)で確認します。
