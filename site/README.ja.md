# ドキュメントと Playground を手元で動かす

[English](README.md) ・ [ガイド一覧](../docs/README.ja.md) ・ [Playground を開く](https://immutive.github.io/StructuralView/ja/playground/)

目次やガイドの変更前に、[Pages の目的と全体設計](EDITORIAL.ja.md)を確認します。

## 初めての読者が導入を判断するまで

トップの C#、型付きの項目、翻訳表、現在値と変更点、`FirstView.zip` は[入門の原稿](../docs/quick-start.ja.md)から[生成](localized.py)します。最初にスキーマ全体を比較し、項目の選択は任意の操作にします。パッケージ検査で両言語の出力を照合し、ブラウザーでは言語と表示の切り替えをスクリプトの有無にかかわらず試します。

続いて[例 48](Scenarios/Case48.cs) の単価を 50 にし、画面と帳票の食い違いを再現します。共通の定義を使う図では、単価から小計に切り替えると画面・帳票・監査ログが一緒に変わります。次に標準 C# の例と使い分け、導入の判断材料を示します。

用途に合わせるときは[見積もりの 3 例](../docs/first-schema.ja.md)から、属性での宣言、動的な定義、拡張を示します。モデルを先に表示し、コピー時は原稿どおり型宣言を末尾に置きます。各ファイルと `--price-only` の出力を照合します。

[日英のレポートを作る入門](../docs/quick-start.ja.md)と[キーで照合する演習](../docs/package-usage.ja.md)を分けます。パッケージの検査では、配布候補のファイルを使い、[掲載手順を両 SDK で実行](../eng/verify_usage.py)します。[バイナリ互換性の検査](../eng/compat.py)はv0.3.0 と v0.4.0 のそれぞれでビルドした利用側を使います。

Playground の初期画面、記録と同じ入力、JavaScript 無効時は、例 48 の実行記録であることを明示します。別の例や入力を指定した場合は起動中や失敗時も無関係な実行記録を隠し、二つの一覧へのリンクを残します。起動エラーは失敗したときだけ表示します。日英のブラウザー検査では、起動の遅れ、スクリプトの読み込み失敗、WebAssembly がない場合、同じリンクでの再試行、JavaScript 無効時の表示を確認します。

[スキーマの図](../docs/concepts.ja.md)は、[ビルドした実行例](OrderSample/Tour.cs)の出力を切り替えます。明細 8 と小計を追加し、送料の扱いを 3 通り試します。明細が増えても、選んだ明細とそのレポートが同じことを確認します。ツリー、表、4 形式のソースを日英で検査します。[導入ガイド](../docs/adoption.ja.md)にはチームで確認できる根拠を掲載します。

## 入門の例を再利用し、読み進め方を検査する

[スキーマの作り方](../docs/schema-sources.ja.md)は、[入門](../docs/quick-start.ja.md)の例を使って 3 通りの定義を試せるようにします。[原稿の組み立て処理](../eng/schema_sample.py)でレポート処理の一致を確認し、コピー用の全文、`SchemaSources.zip`、[.NET 10 と 11 の実行検査](../eng/verify_usage.py)に同じ `Program.cs` を渡します。両方の ZIP はプロジェクト、入力、リソースを共有します。定義、キー、パス、要素の欠損、取得値、選択の相互復元は[別の期待値](../eng/SchemaSampleChecks.cs)で検査します。図には実行記録を使い、GitHub でも読める表を残します。

`python eng/dev.py check quick` で、対訳の節の欠落、コード例の位置のずれ、目次の登録漏れ、準備手順の循環を検出します。別ページの準備が必要なら、該当する節に直接リンクし、[PREPARATION](navigation.py) に登録します。入門から直接試す例は [EXAMPLE_GUIDES](navigation.py) で管理します。[利用場面](../docs/use-cases.ja.md)と[実務例](../docs/workflows.ja.md)の表では、結果欄の末尾に ` · ` と API 名のリンクを付け、該当する解説の節を指定します。英語版では対応する節にリンクします。Playground はこの欄から解説への戻り先を取得します。ブラウザー検査で往復と、コピーした全文と ZIP 内のコードの一致を確かめます。

初見の読者にはリンクや API を教えず、既存の型で帳票を再利用する、並べ替えた要素を追う、変更を一つ隠して履歴に残す、といった課題を一つ渡します。版、言語、開始 URL、最初の選択、迷った箇所、本人が結果をどう説明したかを [#168](https://github.com/Immutive/StructuralView/issues/168) に記録します。[課題文と記録用紙](READERS.ja.md)を使います。入口の違いを比べるときは、別の初見の人に同じ課題を渡します。観察していない課題は未確認とします。

## 注文を編集して試す

[OrderReview のモデル](../tests/OrderExample/Order.cs)で不変な注文を 2 つ比較します。数値を編集して入力欄を離れると、編集中の注文を新しいスナップショットに置き換えます。入力した値はブラウザー内に留まります。

1. 明細 7 は単価が 100 から 50 になり、数量が倍になっています。小計は 100 のままです。最初に選択した項目のうち、単価と送料だけが変わります。
2. 単価を 75 にして Tab キーを押すと、小計が 150 になります。数量も選ぶと変更は 4 件です。
3. 「新規保存」で明細 7 の設定を保存し、「全明細」に変えてもう一度保存します。保存した設定の一覧から 1 件ずつ復元、削除できます。注文の編集結果はそのままです。
4. 「初期値に戻す」を押し、変更後と変更前に 1 件ずつ明細を追加します。どちらも ID は 9 です。片方で 9 を削除して追加すると、その側だけ 10 になります。
5. 「表示」でツリー、一覧、グループ別を切り替え、送料を隠してみてください。Markdown、HTML、JSON、XML は表示した内容を使います。比較は増えず、変更件数には送料も含まれます。
6. 別の[単価の遅延評価の例](../examples/ViewComposition/PricedLine.cs)も試せます。先頭明細の数量だけなら単価の取得は 0 回です。単価・小計・税額を加えると、1 回の取得結果を共有します。

[ビルドできる 2 つの C# 実装](OrderSample/Program.cs) ・ [選択のコード](Playground.Core/Picker.cs) ・ [回帰テスト](Playground.Tests/Program.cs)

[保存する設定](Playground.Core/Editor.cs)は、このタブの `sessionStorage` に名前と選択条件だけを記録します。初期化や再読み込み後も残ります。保存領域を使えない場合はページを離れるまで有効です。キー指定と全明細はライブラリの選択保存も試せます。注文全体と単価の絞り込みは Playground 内だけで復元します。出力タブの JSON は表示用レポートです。

## 利用場面ごとに試す

[利用場面の表](../docs/use-cases.ja.md)の番号から起動するか、Playground の「利用例」で番号・API 名を検索します。数値を変えて実行結果を確かめ、同じ画面でソースと手元での実行コマンドを確認できます。[複数の操作を組み合わせる例](../docs/workflows.ja.md)もあります。

[単価 50 の明細を追う](https://immutive.github.io/StructuralView/ja/playground/?case=48&value=50)のように、入力を変えた後の URL で結果を共有できます。利用例・実務例のキーと整数（1〜99）を使います。初期値の 7 は URL から省略します。

## ローカルで実行する

[global.json](../global.json) が指定する SDK、.NET 10 SDK、Python 3.12 の仮想環境を用意し、リポジトリのルートで次を実行します。初回のインストールとビルドにはネットワーク接続が必要です。両言語の操作例を収録する場合は、Chromium で日本語を表示できるフォントも用意してください。

```sh
python -m pip install -r site/requirements.txt
python -m pip install -r site/browser-requirements.txt
python -m playwright install --with-deps chromium
python eng/dev.py check site --base origin/main
python -m http.server 8000 --bind 127.0.0.1 --directory artifacts/pages
```

[手元のサイト](http://127.0.0.1:8000/ja/)を開きます。サブディレクトリにも配置できます。ブラウザー検査では専用のローカルサーバーを起動し、`/StructuralView/` 以下を確認します。初回の変更件数が見えるまでの時間と実行環境の転送サイズを記録します。回線、キャッシュ、端末によって値は変わります。既存の Chromium を使う場合は、ダウンロードを省いて `CHROMIUM_PATH` に実行ファイルを指定できます。

README の操作例を更新する場合のみ、ビルド後に FFmpeg を用意し、次のコマンドで両言語の GIF を収録します。再ビルドすると生成サイトにも反映されます。

```sh
python site/record.py
```

## すべての公開 API を Playground で使う

API の追加や変更と同じ PR で、想定する利用場面を掲載します。利用者の判断を起点に、モデルと入力を示し、対象のオーバーロードを呼び、結果を確認できるようにします。レビューでは、項目を取り違えやすくないか、エラーを見落とさないか、型付きで選べる項目を文字列で指定していないかも確認してください。

1. 基本はブラウザーで WebAssembly が動く[番号付きの例](Scenarios/Case22.cs)です。[Samples.cs](Scenarios/Samples.cs) と日英の[利用場面の表](../docs/use-cases.ja.md)に登録します。Reflection、リソース、ファイル形式などが関係するときは、[実務例](../examples/Workflows/Program.cs)にも登録できます。日英の[ガイドの表](../docs/workflows.ja.md)と [catalog.py](catalog.py) の両言語のラベルを追加します。ガイドに登録と同じキーを書き、実装した C# ファイルにリンクします。実務例はビルド時に記録した結果をブラウザーに表示します。
2. 利用者にとって大切な結果を独立に確かめる検査を足します。次のコマンドで期待結果の候補を作り、コピーする前に差分を確認します。

```sh
python site/verify_examples.py --record
git diff --no-index site/expected.json artifacts/playground-api/expected.json
```

3. 差分を例の目的と照合します。[expected.json](expected.json) には、言語・例ごとに入力 7 と 33 の結果全文と、入力順に並べた全 99 件の結果の UTF-8 JSON 配列から計算した SHA-256 を保存します。ハッシュだけが変わったときも `artifacts/playground-api/` の出力配列を調べ、変更前の版と該当する入力での実行結果を比べます。確認した差分だけを反映してください。CI は期待結果を書き換えません。
4. [`python eng/dev.py check site`](../eng/README.ja.md) を実行します。[公開 API 索引](../docs/public-types.ja.md)からソース行と Playground の例を確認します。生成する選択式を増やしたときも、実際のモデルで使う例を用意します。

### 検査で分かること

- [ビルド](verify_examples.py)では .NET 10 と 11 の `en-US` と `ja-JP` で入力 1〜99 を実行し、再現性、ランタイム間の一致、承認済みの期待結果を調べます。[Chromium](smoke.py) では Pages と同じサブパスで日英の全例を開きます。入力 7 と 33 で操作、出力、ソース、コマンド、URL を照合し、注文編集、保存設定、読込失敗からの復帰も確認します。
- [Roslyn](../eng/PlaygroundApi/Inventory.cs) で `Immutive.StructuralView.dll` の公開宣言を調べ、掲載する C# を実際の参照と生成器で解析します。オーバーロード、プロパティの読み取りと初期化、属性、コールバック、列挙値を区別します。対象は Playground に登録したソースに限ります。テストやガイドに書いただけでは通りません。
- 呼び出し、定数、コールバックは Coverlet で .NET 10 での実行を調べます。その行に計測点がない場合は対応する式や文の範囲を確認します。型と属性はコンパイラーで利用を確認します。行の実行記録だけでは同じ行の二つの呼び出しを区別できず、結果が妥当かも判断できません。利用例のレビューと個別の回帰テストを続けます。
- 集計対象は開発者が定義した API です。C# がレコードに合成する補助メソッドや各アプリのモデルに生成するメンバーには、別途[互換性の検査](../docs/compatibility.ja.md)があります。[IL の参照調査](../eng/ApiUsage/README.ja.md)はテストや生成コードも含めるため、集計方法が異なります。

## 更新と公開

- 選び方を図で示すときは、GitHub でも読める比較表を原稿にします。[図の生成](decisions.py)では日英の表と入力 50 の C# の結果を照合します。[ブラウザー検査](smoke.py)では見出し・API・利用例の検索、目次、図のキーボード操作、共有 URL からの再現を確認します。
- [ガイド](../docs/README.ja.md)は英語・日本語の両方を編集し、[navigation.py](navigation.py) に両言語の項目名を加えます。リポジトリの Markdown を変換して内部リンクを解決し、言語別の検索データを作ります。Ctrl/Cmd+K で検索を開けます。WebAssembly を読み込むのは Playground だけです。[公開メンバーの索引](../eng/ApiUsage/README.ja.md)は同じビルドの静的な参照から作ります。利用場面を追加する場合は、両言語の表、[Samples.cs](Scenarios/Samples.cs)、対応する C# ファイルを更新します。先頭のコメント 2 行には日英を併記します。
- [Verify](../.github/workflows/verify.yml) で C# の実行例を検査し、実際の生成器でアプリをビルドしてトリミングします。対訳とリンクの検査後、Chromium で操作を確認します。PR では公開しません。`main` への push 時に検証したサイトを 30 日間保存します。
- **Settings → Pages → Source** を **GitHub Actions** に設定します。最新の `main` への push がすべての検証に通ると、[Publish Pages](../.github/workflows/pages.yml) がその成果物を公開します。公開直前にもコミットと検証結果を照合します。再公開する場合は保管期間内に `main` で Publish Pages を実行します。期限切れの場合は新しい push と検証が必要です。手動の Verify では公開用の成果物を作りません。
- サイトは `main` に追随します。「最初の比較」で使う版を GitHub Releases と NuGet.org の両方から取得できるまでは、公開中のサイトを維持します。公開が見送られた場合は、[配布物を検証](../eng/README.ja.md#github-の配布物を-nugetorg-で公開する)してから `main` で Publish Pages を実行してください。サイトのビルドや公開で NuGet パッケージは発行されません。フォントの [Inter](assets/inter-LICENSE.txt) は SIL Open Font License に基づきサイト内で配信します。
