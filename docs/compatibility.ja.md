# パッケージを更新するときの確認

[English](compatibility.md) ・ [ガイド一覧](README.ja.md)

現在のアプリを移行する場合は、[v0.3.0 からの更新](#v030-から更新する)、[v0.2.0 からの更新](#v020-から更新する)と[旧版でも選択を使う場合](#保存した選択を旧版でも使う場合)を先に確認してください。

| 現在の版 | コードの修正とビルド | v0.4.0 で確認する設定 |
|---|---|---|
| v0.1 | [v0.2 での変更](upgrade-0.2.ja.md)と下の 2 行を順に確認し、モデルと利用側を再ビルドする | 元のファイルを残し、代表的な入力で結果を照合する |
| [v0.2](#v020-から更新する) | アセンブリ参照と補助型の指定を修正し、再生成して利用側もすべて再ビルドする | 入れ子の項目とキーの照合規則を確認し、形式 1 の `ByKey`・`All` は選び直す |
| [v0.3](#v030-から更新する) | 参照版をそろえて再ビルドし、列挙キーの重複指定を確認する | 規則 ID、単位、意味を確認する。v0.3 でも読む間は列挙キーの個別保存を待つ |

どの版からでも、[復元の前に保存した定義を照合](restart.ja.md)し、既知の入力で結果を確認して別名で保存します。復元できても業務上の意味が変わっている場合があります。

## v1.0 以降の互換性

v1.0 の安定版から [Semantic Versioning](https://semver.org/lang/ja/) に従います。以下はそのときの更新判断です。v0 系では非互換変更に `breaking-change` と移行例を付けます。

| 保証するもの | メジャー版を上げる例 |
|---|---|
| サポートする環境での公開 API のソース・バイナリ互換性 | 公開メンバーを廃止する、既存の名前付き引数を変える、オーバーロードの追加で有効な呼び出しを曖昧にする |
| モデルを再ビルドして利用する生成コードの入口と型付きの選択式、診断 ID と既定の重大度 | 有効だった `Order.StructureFields.Lines.ByKey(7).Price` が使えなくなる、既存の診断をエラーに変える |
| 同じ定義・規則と妥当な入力に対する比較と取得の意味 | キーの対応、等価性、欠損と null の区別、並べ替えの判定、公開仕様で定めた順序を変える |
| サポート対象の保存済み定義・選択を、同じ契約のもとで新しい版が読めること | 既存の選択を移行なしで読めなくする、保存したキーや項目 ID を別の意味に解釈する |

互換性を保つ新機能はマイナー版を上げます。例えば、従来の呼び出しに干渉しない選択方法の追加が該当します。公開仕様に沿った不具合修正や、結果を変えずに割り当てを減らす変更はパッチ版を上げます。既存の有効な利用例を壊す修正は、修正の目的だけでパッチと判断しません。

生成補助型の名前や番号、生成ソースの実装、診断・例外の文面、未規定の列挙順、JSON の空白やプロパティ順、特定の処理時間は保証の対象外です。モデルとその利用側はそろえて再ビルドします。保存形式の保証は過去の版からの読み込みが対象です。新機能を使った選択を以前の版に戻すことや、アプリで取得関数や照合規則を変えた場合の自動移行は保証しません。

## v0.3.0 から更新する

v0.4.0 ではツリー・比較とそれぞれの表示から [JSON・XML レポート](rendering.ja.md#表示したレポートを-jsonxml-に出力する)を出力できます。選択と定義の保存形式は変わりません。レポートの JSON を `RestoreSelection` に渡すことはできません。

[v0.3.0](https://github.com/Immutive/StructuralView/releases/tag/v0.3.0) から移行するときは、設定の共用や保存済みの定義の更新に先立ち、次の点を確認してください。

- **列挙キーの保存**　形式 2 の JSON と[分割した列](selection-parts.ja.md)に個別の列挙キーを保存できます。従来の選択は引き続き読めます。v0.3.0 は新しい列挙キーを読めません。設定を共用する間は `All()` を保存し、アプリ側で該当するビットを確認してください。読み込む側をすべて更新するまで旧設定を残します。アセンブリ名、型名、基になる整数型、数値の意味を変更した場合は選択を見直してください。[配送の例](../tests/StructuralView.ViewKeys/FlagSelections.cs)
- **breaking-change — キーの重複**　同じ項目と列挙キーの組を二重に指定すると、キーが欠けている場合も `Select` で拒否します。同じ値の別名も一つの指定にまとめてください。
- **breaking-change — 比較 ID**　`Equality` に明示した規則 ID が有効な単一値の契約に残ります。`WithContract` で比較 ID を省略すると、その ID を保持します。従来の定義と初めて照合すると、比較結果が同じでも新たに差分が出ることがあります。基準の定義を更新する前に、ID と、`A` と `a` など既知の入力の比較結果を確認します。比較 ID を消す場合は比較器を ID なしで再登録します。[一括追加](../tests/ExtensionScopes/BulkViews.cs)では契約を全配置で共有するため、`ExtendShared` や `ExtendAll` の前に追加するスキーマで登録します。[更新時の検査](../tests/SelectionContracts/UpdateAudit.cs)
- **子の定義を取り出す場合**　`Group` や `Extend` で配置した Reflection の一覧から要素定義を取り出しても、宣言元の比較規則が有効になります。従来の既定比較に依存していた場合は[要素の例](../tests/TypedPricing/TypeRules.cs)を確認し、意図した規則を指定してください。

## v0.2.0 から更新する

モデルを定義したプロジェクトと、それを参照するプロジェクトのパッケージをそろえて再ビルドします。以前の定義と選択は、移行後の結果を確認するまで残しておきます。復元に成功しても、単価の単位や計算規則の変更を見落とすことがあります。[注文の更新例](../tests/SelectionContracts/UpdateAudit.cs)のように、定義の差分と、既知の入力に対する値の両方を確認してください。v0.1.0 を使っている場合は [v0.2.0 への移行手順](upgrade-0.2.ja.md) も確認してください。

### breaking-change — アセンブリ名の変更

NuGet パッケージ ID と公開 API の名前空間は引き続き `Immutive.StructuralView` です。モデルに生成される補助型はそのモデルの名前空間に入ります。アセンブリ名をそれぞれのルート名前空間に合わせました。

| 用途 | v0.2.0 | v0.3.0 |
|---|---|---|
| 実行時ライブラリ | `StructuralView.dll` | `Immutive.StructuralView.dll` |
| ソース生成器と診断 | `StructuralView.Generator.dll` | `Immutive.StructuralView.Generator.dll` |

コンパイル済みのアプリは旧名を参照します。DLL の差し替えだけでは移行できません。

1. モデル、プラグイン、アプリのパッケージ参照を同じ版に更新します。DLL を直接参照する設定や `Assembly.Load("StructuralView")` などで名前を指定している箇所も変更します。
2. ソリューションのルートで `dotnet build -c Release -t:Rebuild` を実行し、生成コードとそれを参照する側をすべて更新します。旧 DLL の残らないディレクトリに出力してください。
3. [注文の利用例](../eng/compat/Program.cs)のように、保存済みの選択を復元し、読み取った値を確認します。標準の選択のためにアセンブリ名を書き換える必要はありません。アプリが独自にアセンブリ修飾型名を保存している場合はその情報も更新します。

### breaking-change — 生成される補助型の改名

一覧を扱う補助型の名前が `Rows1` から `Repeat1<TScope>`、要素を選んだ後の補助型が `Row1` から `Element1<TScope>` に変わりました。グループや辞書にも配置を区別する型引数が加わります。末尾の番号はモデルの構成で変わります。以前の型名をコードに書いている場合は、[注文の例](../eng/compat/Program.cs) のように型推論を使えます。

| 更新前 | 更新後 |
|---|---|
| `OrderStructure.Rows1 lines = Order.StructureFields.Lines;` | `var lines = Order.StructureFields.Lines;` |
| `OrderStructure.Row1 line = lines.ByKey(7);` | `var line = lines.ByKey(7);` |

別のライブラリに項目を渡す場合は、例えば `StructureSelection<Order> price = lines.ByKey(7).Price;` と書けます。生成型を公開するモデル DLL だけを差し替えると、以前の戻り値の型を参照するコードが動かなくなる場合があります。呼び出し側も一緒に再ビルドします。

辞書の `MapRowsN<TKey>` は `MapN<TKey, TScope>` に変わりました。名前の衝突を避けるため末尾に `_` が付く場合があります。拡張メソッドを静的に呼ぶ場合は名前付き引数を `Get(row: …)` から `Get(element: …)` に変えます。同じ定義と照合規則なら単価の選択を復元できます。`Count` やタプルの別名を保存した場合は次の例外を確認します。

### breaking-change — 入れ子の一覧と読み取れる項目のない型

生成した定義で `List<List<int>> Batches` の内側の `Count` や `Capacity` を保存していた場合、
移行後の定義ではその経路を復元できません。数量を選ぶ場合は `Batches.All().All()` のように
[各段の範囲を指定](generated-shapes.ja.md#一覧の要素がさらに一覧の場合)して保存し直します。
件数が必要な場合は、アプリで件数を単一値として明示します。

コレクション自体を継承する生成ルートは `SVGEN002` になります。一覧をレコードの項目にするか、
Reflection で明示的に読み取ります。公開項目を読み取れない `object` なども同じ診断になります。
具体的な宣言型にするか、値そのものを比較する場合は `StructureSchemaScalar` を指定します。
これらの移行例は[在庫と価格表の検査](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs)で確認できます。

### breaking-change — 継承とタプルの生成結果

[継承とタプルの検査](../tests/StructuralView.GeneratorTests/GeneratedShapes.cs) の `CheckEffectiveMembers` では、
同名の非公開メンバーがある場合でも基底の公開宣言から値や照合キーを取得します。
以前の生成コードが別のキーを読んでいた場合、保存した指定が引き続き目的の要素を指すか確認します。

名前付きタプル `(int A, int B) Pair` を選択するとき、生成された項目の `Pair.B` は `Pair.Item2` に書き換えます。モデルのタプル自体には引き続き `B` という名前でアクセスできます。
自動 ID で別名の方を保存していた場合は、元の選択を残したまま実フィールドで選び直して保存します。
同じ項目を二度数えていた比較結果や集計も確認してください。[対応するタプルの範囲](generated-shapes.ja.md#継承した項目とタプル)

### breaking-change — 繰り返しに対する条件を型で区別する

[明細を商品コードで絞る例](selection.ja.md#明細の商品のコードで絞る)のように、生成した一覧の `Where` と `WhereDisplayValue` には同じ一覧で選んだ項目を渡してください。`lines.Where(lines.Price, value => value > 10).Price` はそのまま使えます。条件の項目を `StructureField<Line, int> price` と明記して共有していた場合は、`lines.Source.Where(price, value => value > 10).Get(price)` と書き換えます。条件の付かない選択の保存形式は変わりません。

[条件を使う実行例とコンパイルエラーの例](../tests/StructuralView.GeneratorTests/ConditionContracts.cs)では、別の一覧の項目を誤って渡した場合と、共通の項目を明示的に使った場合を確認できます。`Where` などの条件関数を含む選択を `SaveSelection` に渡すと `NotSupportedException` が発生します。条件の種類と引数はアプリで保存し、再起動時に選択を組み直します。

### 保存した設定と比較の確認

- [同じオブジェクト内に重複したプロパティのある JSON](restart.ja.md#保存データに同じ名前が二度書かれていたら)は読み込みを拒否します。以前にその設定を読み込めた場合も、採用すべき値を確認して一つにします。
- [再帰先の比較規則](restart.ja.md#再帰先の比較規則を確かめる)も定義の照合に含めます。以前の定義に記録がない場合は規則の差として表示されることがあります。実際の以前の比較規則と照合してください。
- 同じ不変の入力を左右に渡すと、選択後も差分の取得だけでは項目を読みません。取得に失敗する場合は [詳細を読むとき](design.ja.md#評価と再利用) に例外を観測します。

### そのほかの確認点

- 矩形配列に対する `SVGEN002` は、[生成に対応したモデル](generated-shapes.ja.md)では出なくなります。以前から有効なモデルへの診断や、対応していない型の診断は引き続き検査します。
- キー付きの `Repeat`、`RepeatSelf`、`RepeatReference` は末尾に任意の表示名の関数 `keyLabel` が加わりました。[表示と翻訳の例](display-defaults.ja.md#不足の検査と表示時の補完)のように項目から除いたキーの見出しを設定できます。既存の直接の呼び出しはそのまま再ビルドできます。メソッドをデリゲートに変換していた場合はラムダ式から呼び出してください。
- [固定 ID](stable-ids.ja.md) の指定は任意です。既存の自動 ID と違う ID を付ける場合は、選択の移行を確認してください。[DB に保存する選択](selection-parts.ja.md)と JSON は同じ照合規則を使います。
- `RepeatValues<TCollection, TElement>` が受け取る型の制約を `IReadOnlyList<TElement>?` から `IReadOnlyCollection<TElement>?` に広げました。既存のリストや配列はそのまま使えます。
- レコードの公開プロパティに指定する属性を `[field: StructureSchemaKey]` と書くと、非公開の格納先に付きます。生成時の診断 `SVGEN004` はこの指定を情報として通知します。公開プロパティをキーにしたい場合は `[property: StructureSchemaKey]` に変更し、照合規則と保存済みの選択を確認してください。
- 選択を復元できないときは `ArgumentException` を継承した `StructureSelectionRestoreException` が発生します。従来の `catch (ArgumentException)` は引き続き使えます。例外の型を完全一致で検査している場合は条件を見直します。[設定画面の例](../tests/SelectionContracts/SelectionScreen.cs)のように、例外の `Errors` をまとめて処理します。`SelectionIndex` は保存した指定の 0 始まりの番号で、設定全体の不備なら null です。正しい指定だけが部分的に復元されることはありません。

## 保存した選択を旧版でも使う場合

形式 2 でも、復元先に同じ定義と照合規則が必要です。[利用側の検査](../eng/compat/Program.cs) では明細 7 の価格を選び、v0.2.0 と候補版で互いに復元します。明細の順番が変わってもキーで同じ価格を取得します。

候補版で価格と追加項目 `DoublePrice` を一緒に保存すると、その項目がない旧定義では注文のスキーマ ID が同じでも選択全体が拒否されます。元の設定を保持したまま、旧版で必要な項目を確認し、例えば `schema.Select(lines.ByKey(7).Price).SaveSelection()` で別の設定として保存します。照合規則を変更する場合は [復元の条件](keys.ja.md#保存した選択を復元する) も確認してください。

## 配布ファイルで互換性を検査する

[通常の検証](verification.ja.md) は、今回作成したパッケージを参照して利用側をビルドし、[v0.2.0 の基準](../eng/compat/0.2.0) からの差分を照合します。候補版だけを検査する場合は、リポジトリのルートで次を実行します。

```sh
dotnet pack src/StructuralView -c Release -o artifacts/compat
python3 eng/compat.py artifacts/compat/Immutive.StructuralView.*.nupkg
```

出力先には候補版を一つだけ置きます。[Linux の CI](../.github/workflows/verify.yml) と同じ検査をするには、[v0.2.0](https://github.com/Immutive/StructuralView/releases/tag/v0.2.0)、[v0.3.0](https://github.com/Immutive/StructuralView/releases/tag/v0.3.0)、[v0.4.0](https://github.com/Immutive/StructuralView/releases/tag/v0.4.0) の配布パッケージを `artifacts/baseline` に置きます。生成器と利用側のコードを実行する前に、[各ファイルの SHA-256 を照合](distribution.ja.md#入手したファイルを確かめる)してください。各オプションは単独でも使えます。

```sh
python3 eng/compat.py artifacts/compat/Immutive.StructuralView.*.nupkg \
  --baseline artifacts/baseline/Immutive.StructuralView.0.2.0.nupkg \
  --binary-baseline artifacts/baseline/Immutive.StructuralView.0.3.0.nupkg \
  --report-baseline artifacts/baseline/Immutive.StructuralView.0.4.0.nupkg
```

`--baseline` は旧版の実物から基準を再確認し、両版での選択の相互復元と、追加項目を旧版に戻したときの拒否・再選択を検査します。さらに、v0.2.0 でコンパイルした利用側が候補版の DLL だけでは旧名の参照を解決できないことと、同じ利用側のソースを候補版で再ビルドすると元の選択から明細 7 の価格を取得できることを確認します。

`--binary-baseline` は v0.3.0 を参照する[注文の利用例](../eng/compat/Program.cs)を .NET 10 と .NET 11 でそれぞれ一度だけビルドします。利用側と生成したモデルをそのままにして、`Immutive.StructuralView.dll` だけを差し替えます。実行のたびに、読み込んだ DLL の SHA-256 を対象パッケージ内の DLL と照合します。型付きの指定 `lines.ByKey(7).Price` を両版で保存し、互いに復元します。明細を並べ替えてもキーが 7 で、価格が 100 から 50 に変わることを確認します。両版で v0.3.0 の全ビットの選択を復元します。候補版が保存した個別のビットの指定は候補版で復元でき、v0.3.0 では選択番号 0 で拒否されることを確かめます。モデル DLL だけを生成し直して古い利用側と組み合わせる場合は別途検査が必要です。

`--report-baseline` は v0.4.0 でビルドしたアプリで同様に DLL を差し替えます。各版で保存した個別のビットをもう一方の版で復元します。JSON と XML の帳票で単価の変化が 100 から 50 になること、形式ごとに文字列と `TextWriter` の出力が一致することも確認します。

### 差分の読み方

[検査プログラム](../eng/compat.py) はパッケージごとに一時フォルダーを使い、単独のローカルフィードから指定した版を復元します。安定版の .NET 10 SDK に含まれる Roslyn で [DLL の宣言と診断](../eng/compat/Contracts.cs) を読みます。公開宣言と生成結果は順序をそろえ、基準から消えた行を `-`、増えた行を `+` で記録します。

| 検査 | 読み取れる変更 |
|---|---|
| [公開 API](../eng/compat/api.diff) | 公開型と入れ子の型、公開・継承先向けのメンバー、基底型、インターフェイス、引数名・型・既定値、戻り値、null 許容、ジェネリック制約、プロパティの取得・設定方法、列挙値、一部の属性 |
| [生成結果](../eng/compat/generated.diff) | 注文の入口、位置・キーでの選択、生成された補助型。候補版のみで検査する入れ子の在庫モデルには、辞書の `Key` と同名の項目や集合を含む |
| [診断](../eng/compat/diagnostics.diff) | ジェネリックなルート、矩形配列、重複キー、非公開フィールドへの属性に対する診断 ID と重大度 |
| [利用側の実行](../eng/compat/Program.cs) | 順序を変えた明細の価格差、欠損と null、表示の既定値、生成と実行時の項目選択、型全体と共有定義への追加で同じ配置を選んだ場合の保存・復元 |

登録済みの差分と違えば、追加だけでも検査が止まります。署名変更は古い行の削除と新しい行の追加として現れます。制約の緩和など既存の呼び出しを維持できる場合も、追加したオーバーロードによって呼び出しが曖昧になる場合もあります。変更の影響は該当する利用例で確認します。

意図した変更は、移行例と必要なテストを用意した上で、上のコマンドに `--update` を付けて差分だけを更新します。基準のファイルは維持します。`git diff -- eng/compat` で各変更を確認し、`--update` を外してもう一度検査してください。

診断文の文言、生成ソースの空白や内部実装、すべての属性、任意のモデルや比較関数の意味まで機械的には判定できません。値・順序・表示や保存形式の振る舞いは [検証手順](verification.ja.md) の実行テストも合わせて確認します。

移動した項目があれば[新旧の親 ID を照合](stable-ids.ja.md)してから移行を確定します。
