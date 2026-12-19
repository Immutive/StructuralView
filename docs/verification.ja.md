# 検証手順

[English](verification.md) ・ [ガイド一覧](README.ja.md)

パッケージを使って動作を試すだけなら、[新しいアプリを作る手順](package-usage.ja.md)から始められます。以下はソースから検証する場合の手順です。リポジトリを Git で取得し、[通常の検証](#通常の検証)を実行してください。

| 目的 | 手順と確認点 |
|---|---|
| パッケージを試す | 一つの SDK で[入門](quick-start.ja.md)を動かし、日英で同じ 2 件の変更を確認する |
| CI の結果を再現する | コミット、OS、ランタイムを合わせ、両方の対象で[通常の検証](#通常の検証)を実行する |
| 配布候補を評価する | [配布物](distribution.ja.md)と[追加の検証結果](assurance.ja.md)を調べ、利用環境でも発行したアプリを試す |

## 利用場面の照合

`python3 eng/verify.py` は[利用場面](use-cases.ja.md)と、テストで実際に通過した番号・ソースファイルをプロジェクトと対象フレームワークごとに照合します。番号の抜け・重複、存在しない例、テストの呼び出し忘れがあると失敗します。別アセンブリの例はパッケージの作成後に検査します。

新しい利用場面は末尾に番号を追加し、入力・操作・期待値を検証した場所で `UseCase.Verified(番号)` を呼びます。対応表のリンクはそのファイルに向けます。[verify_cases.py](../eng/verify_cases.py) の `MIN_CASES` を新しい件数まで引き上げます。[公開型と利用場面](public-types.ja.md)にも番号を追加します。今回のパッケージから取得したすべての公開型について、型の登録が一度ずつあり、各番号に実行例があることを確認します。分岐の網羅性や期待値の妥当性、新たな要望の未登録は自動で判定できないため、[変更時の確認事項](../AGENTS.md)に沿ってレビューします。

公開 API を変更したら、同じ PR で想定する利用場面を Playground に掲載します。CI は実行時ライブラリの公開宣言と掲載する C# を突き合わせ、呼び出し箇所と実行行を照合します。全 99 入力の結果を承認済みの期待結果と比較し、ブラウザーで日英の全例を 2 入力ずつ操作します。[更新手順](../site/README.ja.md)に従って差分を確認し、[番号付きの例](../site/Scenarios/Samples.cs)と[実務例](workflows.ja.md)を[公開 API ガイド](public-types.ja.md)に対応させます。間接的な利用は[ビルド後の参照元](../eng/ApiUsage/README.ja.md)も調べます。実際の目的に沿った例か、使いやすいかはレビューで確認します。

## 実行する環境と件数

検証ログには実行後に件数と対象を出します。通常の検証は Windows と Linux で .NET 10・11 の安定版 SDK を使って実行します。パッケージの対象は `net10.0`、例は C# 14 です。Native AOT では Linux x64 で生成と手書き定義を検査します。Reflection、ほかの OS や CPU に対する Native AOT の動作はこの検証の対象外です。

| 検査 | .NET 10 | .NET 11 |
|---|---|---|
| 通常のテスト用コンソール | 14 本 | 14 本 |
| ガイドのプログラム全文を別アプリで検査 | 18 本 | 18 本 |
| パッケージの公開型を照合するアプリ | 1 本 | 1 本 |
| 別アセンブリの翻訳を使うアプリ | 1 本 | 1 本 |
| パッケージを使う注文・ツリー・合成例 | 3 本 | 3 本 |
| 空の作業場所への導入 | SDK 10 で 2 手順 | SDK 11 で 2 手順 |

通常のビルドには SDK 11 を使います。同じ `net10.0` のライブラリを二つのランタイムから使えることを検証します。[対象一覧](../eng/verify_matrix.py)をテストのプロジェクト宣言と照合し、実行する DLL の `runtimeconfig.json` も検査します。指定した版のパッチ更新だけを許可し、別のメジャー版への切り替えを防ぎます。パッケージ利用側の追加検査では SDK 10 で生成器を実行できることを調べます。

ガイドは英語版（`.md`）を標準とし、日本語版（`.ja.md`）を同じ場所に置きます。冒頭に言語を切り替えるリンクを付けます。リポジトリの中では読んでいるブランチやタグから離れずに済むように、相対リンクを使います。図も同様に `.svg` と `.ja.svg` に分けます。[パッケージの README](distribution.ja.md#パッケージからガイドを開く) には絶対 URL を使います。

[文書の検査](../eng/verify_docs.py)では、Markdown の相対リンクと見出しへのリンクを確認し、日本語版と英語版の README から、言語を切り替えずに `docs` の各ページにたどり着けるか調べます。リンクの検査は外部 URL とコードブロック内の記述を除きます。対訳の有無、相互リンク、参照するガイドとサンプル、実行するコマンドとコードの一致も確認します。訳文が同じ意味を伝えているかは別途レビューしてください。

GitHub Pages とオフラインの両方で、[概要とインストール](overview.ja.md)を注文例の原稿として使います。インストールコマンドはリポジトリの README、コードと出力は [OrderReview](../examples/OrderReview/Program.cs)、数値書式は [OrderExample](../tests/OrderExample/Program.cs) と照合します。

さらに、[型別の規則と独自状態](type-rules.ja.md)、[一括計算](bulk-pricing.ja.md)、[固定 ID](stable-ids.ja.md)、[選択の保存部品](selection-parts.ja.md)、[生成コード](generated-shapes.ja.md)、[商品コードの条件](filters.ja.md)、[表示と翻訳](display-defaults.ja.md)、[表の出力](rendering.ja.md)、[配列から金額を選ぶ例](sequences.ja.md) の `Program.cs` をガイドから取り出し、作成したパッケージだけを参照する別々のプロジェクトで実行して出力を照合します。日本語版と英語版のコードと期待する出力の一致を確認し、共通のプログラムを各ランタイムで 1 回ずつ検証します。
[編集用のデータをコピーする例](overview.ja.md#編集中のデータを比較用にコピーする)と[実行時に列を選ぶ例](selection.ja.md#項目を画面で選ぶ)もそれぞれ単独で実行します。

[配送モデル](../eng/package-resources/ShippingModels/Shipping.cs)と翻訳を含む DLL を、[注文アプリ](../eng/package-resources/ResourceClient/Program.cs)から参照します。モデル側のアセンブリにだけ翻訳の既定値があります。日本語ファイルには個口数と通常配送の訳があります。配送方法の見出しと速達の訳は不足として検出し、表示するときは既定言語を使います。生成と Reflection の両方で、日本語から英語に切り替え、日本語に戻した結果を調べます。

[順序と表示の形式検証、カバレッジ、変異テスト](quality.ja.md)と[追加の品質検査](assurance.ja.md)はそれぞれ検査する範囲と手順を記載しています。

## 通常の検証

設計を変更するときは、[概念設計](design.ja.md) から対応する例とテストをたどります。採用した設計と理由を実装・テストと同じ PR で更新し、リンク先の例が説明どおりに動くことを確認してください。

[global.json](../global.json) で指定した .NET 11 SDK と安定版の .NET 10 SDK、Python 3.9 以降を使います。リポジトリのルートで実行します。Windows で Python のコマンドが `python` の場合は、以下の `python3` を `python` に置き換えます。

```sh
python3 eng/verify.py
dotnet run --project benchmarks/StructuralView.Benchmarks -c Release -- --verify
```

最初のコマンドは警告をエラーとしてビルドし、各テスト用コンソールを起動します。生成コード、Reflection、実行時定義の値・経路・比較・書式を照合します。パッケージを一時ディレクトリで作り、ソースを参照できない利用側から [注文の例](../examples/OrderReview/Program.cs) を実行します。Markdown と HTML の出力をファイル単位で照合します。[Reflection の例](tree.ja.md) もパッケージから実行し、自作のツリー表示を生成版と照合します。

`artifacts/guides/` の HTML ファイルを開くと、各プログラムと検証済みの実行結果を並べて読めます。ランタイムごとに 1 ファイルあります。GitHub Actions では、成功した [Verify の実行結果](https://github.com/Immutive/StructuralView/actions/workflows/verify.yml)から `usage` をダウンロードできます。

[選択・比較・表示の組み合わせ](combination-tests.ja.md) では、小さな注文を全列挙し、独立して計算した期待値を実際の結果と照合します。

[取得済みのツリーのテスト](../tests/ChangeReuse/ReuseBoundaries.cs) では一つの注文を別の二つの注文と並行して比較します。取得済みの値と条件判定の失敗を共有し、比較を終えた相手のキーを保持しないことを確認します。[注文の例](../examples/OrderReview/Program.cs) では単価が 100 から 50 に下がる明細を、[在庫の例](../examples/OrderReview/Stock.cs) では辞書と集合のキーの大文字と小文字を変え、再比較と検索の結果を検査します。

[パッケージ更新時の確認](compatibility.ja.md) では v0.2.0 の公開宣言、生成結果と診断に対する差分を検査します。基準版の nupkg も指定すると、実ファイルを使って保存した選択の相互復元と DLL 差し替えを検査できます。

[新規アプリの手順](package-usage.ja.md) と [モデルとアプリを分ける手順](../skills/structuralview/SKILL.ja.md) は、SDK 10 と 11 でそれぞれ新しいディレクトリと空のキャッシュから実行します。復元したファイル、表示例、同梱 README の参照先は [導入の検査](../eng/verify_usage.py) で照合します。

さらに、インストール済みの安定版 .NET 10 SDK のうち最も新しいものを選び、言語バージョンを指定せずにモデルと利用側を別のアセンブリでビルドします。利用側で `Order.StructureSchema` と `Order.StructureFields` を使って明細 7 の単価を確認します。DLL のファイルバージョンはパッケージの数値部分に、アセンブリのバージョンはメジャー番号に連動することも検査します。[動的な項目の追加と属性なしの例](views.ja.md) は .NET 10 と 11 の両方で検証します。

二つ目のコマンドでは [性能とメモリ](../benchmarks/README.ja.md) を調べます。時間計測は並行ビルドが終わってから実行してください。

## 項目の追加と評価を計測する

[追加先ごとの計測](../tests/ExtensionScopes/Measurements.cs) を個別に実行できます。生成した型と手書き定義を使う通常のテストは、引数を付けずに実行します。

```sh
dotnet run --project tests/ExtensionScopes -c Release -f net10.0 -- --measure
dotnet run --project tests/ExtensionScopes -c Release -f net11.0 -- --measure
```

住所の全配置、共有した定義、配送先だけへの追加と、部品ツリーの孫 256 件のうち 1 件または全件を読む場合を区別します。`extend` は定義の追加、`cold` は追加から選択・初回取得まで、`read` は選択済みの定義の再利用、`changes` は変更の件数、`delta` は変更前後の金額の差の合計です。各操作について先に計算結果、値とキーの取得回数を検査し、ウォームアップ後 13 回の中央値を表示します。時間と割り当て量は同じ実行環境で比較してください。

## 他のライブラリとの比較

明細 ID による照合と計算結果の比較は、[専用の手動測定](../benchmarks/Competitors/README.ja.md)で確認します。通常 CI とは独立しています。[測定記録](../benchmarks/README.ja.md#他の実装との比較)から測定したソースと結果の両方を確認できます。

## Native AOT

Linux x64 では C/C++ リンカーと zlib 開発用パッケージを用意し、次を実行します。

```sh
python3 eng/verify.py --aot
```

生成コードと実行時に明示した定義を使うアプリ、ローカルパッケージだけを参照する注文例と別の DLL の翻訳を使うアプリを .NET 10 と 11 の両方でそれぞれネイティブ実行します。[在庫の例](../examples/OrderReview/Stock.cs)では、生成と手書きの間で選択を保存・復元し、販売価格と出荷対象の表記の 2 件だけが変更になることを検証します。Reflection を利用する経路は動的コード生成とメンバー情報を必要とするため、通常の .NET の [OrderTree](../examples/OrderTree/Program.cs) で同じ結果を確認します。

### 別のプロジェクトが持つ翻訳を組み込む

.NET SDK 11.0.101 で `ProjectReference` の参照先に翻訳を置いたところ、公開先に `ja/ShippingModels.resources.dll` があっても Native AOT のアプリでは既定言語で表示されました。ネイティブコンパイラの入力に日本語のリソースが含まれていませんでした。

[利用側のプロジェクト](../eng/package-resources/ResourceClient/ResourceClient.csproj)の `IncludeShippingTranslations` は、.NET 11 の Native AOT 発行時だけ、その DLL の `AssetType` を `resources` に指定します。別のアプリで同じ現象が起きたときは、参照先のアセンブリ名に合わせてください。ライブラリからアプリのビルド設定を変更することはありません。[実行検査](../eng/package-resources/ResourceClient/Program.cs)では、日本語で不足するキー、親言語の利用、既定言語での補完、英語との切り替えを確認します。

## GitHub Release に添付するパッケージ

[配布物とソースの照合](distribution.ja.md) で同梱ファイルとデバッグ情報を確認します。配布が承認されたら、対象コミットの `main` への push で検証が成功したことを確認し、そのコミットのタグと空の Release 下書きを準備します。

1. [Attach verified package to draft](https://github.com/Immutive/StructuralView/actions/workflows/release-package.yml) を main から手動実行します。タグ名は `v0.4.0` の形式で入力します。
2. ワークフローはタグのソースから一度だけパッケージを作ります。[Source Link](distribution.ja.md#インストールした版をデバッグする) の参照先を GitHub と照合し、同じファイルで .NET 10 と 11 の利用例と Linux x64 の Native AOT を検証します。下書きに添付後、再取得した内容が元のファイルと同一か確認します。
3. 成功した実行の概要にある SHA-256 を Release ノートに記載し、タグ・対象コミット・添付内容を確認してから、承認済みの版を公開します。

> ワークフローはタグ作成、添付ファイルの置換、Release の公開を行いません。添付後の照合で失敗した場合は下書きを維持して原因を調べてください。

入手したパッケージは、[取得元に応じてハッシュ値や署名を確認](distribution.ja.md#入手したファイルを確かめる)します。
