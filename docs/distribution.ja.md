# 配布物とソースを照合する

[English](distribution.md) ・ [ガイド一覧](README.ja.md)

本体パッケージ `Immutive.StructuralView` には .NET 10 用の本体 DLL と XML、ソース生成器の DLL、README、LICENSE、NuGet の登録情報を収録します。生成器のビルド時に使う Microsoft.CodeAnalysis.CSharp 4.14.0 は `PrivateAssets="all"` です。Roslyn の DLL やソースは同梱せず、利用側に追加の実行時パッケージを要求しません。ビルド依存や同梱物を変えるときは再配布の条件と必要な表示を再確認します。

Git で取得したソースから [検証手順](verification.ja.md) を実行すると、[配布物の検査](../eng/verify_distribution.py) が実際の nupkg を開きます。

- ファイル一覧と重複、パッケージ名、版、作成者、リポジトリとコミット、依存関係を確認します。両 DLL と XML のバイト列をビルド結果と照合します。
- 両方の DLL に Portable PDB を埋め込みます。[デバッグ情報の検査](../eng/SourceLink/Program.cs)で PDB の識別子を CodeView と照合し、埋め込んだ生成ファイルのチェックサムを確認します。
- 同梱する README を[元のファイル](../src/StructuralView/README.md)と照合します。

## 開発版をローカルで試す

v0.4.0 の配布物は本体のみです。開発中の検証・編集・UI を試す場合は、リポジトリのルートで次のコマンドを実行します。出力先には存在しないディレクトリを指定します。

```sh
python eng/dev.py check packages --output artifacts/packages
```

[パッケージ構成](../eng/package_set.py)に従い、本体、`Validation`、`Editing`、`Blazor`、`WinForms`、`Wpf` の順で、共通のプレリリース版を付けた 6 個の nupkg を作成します。各ファイルの依存関係、XML ドキュメント、ソースのコミットを照合し、各パッケージを単独で参照したプロジェクトで生成コードをビルドします。デスクトップ UI の実行検査には Windows が必要です。

モデルの検証には `Immutive.StructuralView.Validation`、編集には `Immutive.StructuralView.Editing` を直接参照します。UI には対応するアダプターを指定します。出力したディレクトリを NuGet の取得元に追加し、コマンドの最後に表示される版に統一してください。本体と生成器は依存関係から導入されます。Blazor や Windows 向けの Microsoft 製パッケージは NuGet.org から取得できます。

## インストールした版をデバッグする

v0.4.0 では本体とソース生成器のそれぞれにデバッグ情報を埋め込んでいます。デバッガーで Source Link を有効にしてください。IDE が外部コードをスキップする場合は、ライブラリ内にステップインできるように設定します。デバッガーはビルド時のコミットを指定して GitHub からソースを取得できます。生成ファイルは埋め込んだ PDB に含まれます。別途シンボルパッケージを用意する必要はありません。ソースのパスは `/_/src/` で始まるように正規化し、CodeView には PDB のファイル名だけを記録します。

ダウンロードしたパッケージを調べる場合は、同じ版のタグをチェックアウトし、ファイルを `packages` に置いてリポジトリのルートで次のコマンドを実行します。

```sh
python3 eng/verify_source_link.py packages/Immutive.StructuralView.0.4.0.nupkg --online
```

[Source Link の検査](../eng/verify_source_link.py)では、各 PDB にあるソースのパスと SHA-256 を、同じコミットの Git の内容と照合します。`--online` を付けると、GitHub から対象ファイルを取得し、内容も照合します。通常の CI では手元の照合を行い、配布ワークフローではアップロード前に両方を検査します。

## パッケージからガイドを開く

NuGet のクライアントでは、手元にリポジトリがなくても README を読めます。そこで、英語版と日本語版のどちらにも HTTPS の絶対 URL を使います。[パッケージの作成時](../src/StructuralView/StructuralView.csproj)に、元のファイルにある `/blob/main/` の `main` をパッケージに記録するコミットに置き換えます。英語の一覧は `docs/README.md`、日本語の一覧は `docs/README.ja.md` です。開発が進んでも、そのパッケージを作った時点のガイドが開きます。

GitHub Pages は `main` で検証を通過した変更を反映します。現在の入門は**配布版 v0.4.0** が対象です。ページに記載した版を確認してください。開発が先に進んだ場合も、パッケージの版固定リンクから配布時点の説明を読めます。

[導入手順の検査](../eng/verify_usage.py)では、オンラインガイド一覧の URL を言語ごとに確認し、版を固定したリンクの言語と参照先を同じコミットのファイルと照合します。相対リンク、`main` へのリンク、存在しないファイルへのリンクは検査でエラーになります。この照合で GitHub への接続は不要です。

## 入手したファイルを確かめる

[GitHub Releases](https://github.com/Immutive/StructuralView/releases/tag/v0.4.0) から nupkg を取得します。ダウンロード先で次のコマンドを実行し、リリースノートに記載された SHA-256 と照合します。

```sh
sha256sum Immutive.StructuralView.0.4.0.nupkg
```

リリースノートの SHA-256 は GitHub から取得したファイルの値です。NuGet.org では公開時にリポジトリ署名が加わるため、ファイル全体のハッシュ値は変わります。NuGet.org で配布された版では[署名を検証して内容を照合](../eng/README.ja.md#github-の配布物を-nugetorg-で公開する)します。`.signature.p7s` 以外の全ファイルが GitHub の配布物と一致することを確認します。

PowerShell では `Get-FileHash Immutive.StructuralView.0.4.0.nupkg -Algorithm SHA256` を使えます。照合先は v0.4.0 のリリースノートです。

### v0.2.0 の基準を照合する

旧版 v0.2.0 の SHA-256 は `96a6d5c433bd4abaaf5b0a4dd6de838d0f48762baecba1fa4885612547c59dae` です。[CI で使う値](../.github/workflows/verify.yml)と一致することを確認します。別の版では、その版のリリースノートに記載された値を使ってください。

## 利用条件を確認する

この版の本体とソース生成器には [MIT License](../LICENSE) を適用します。著作権表示は `Copyright (c) 2026 Immutive` です。ソフトウェアの複製物または重要な部分を配布するときは、著作権表示と許諾文を含めてください。パッケージのルートに全文を収録しています。

[パッケージの設定](../src/StructuralView/StructuralView.csproj)でライセンス式に `MIT` を指定し、[共通のビルド設定](../Directory.Build.props)で著作権表示を指定します。検査では配布物の登録情報と両者を照合し、同梱した `LICENSE` がリポジトリの原文とバイト単位で一致することを確認します。公開済みの v0.2.0 のパッケージにはライセンス指定がありません。[採用の記録](https://github.com/Immutive/StructuralView/issues/70)

## 配布前の確認

README と XML、サンプルの識別子に個人情報が含まれていないことを確認します。

配布候補が固まったら、[競合比較の記録](../benchmarks/README.ja.md#他の実装との比較)と候補の間に測定対象の変更があるか確認します。新しい測定が必要なときは[手動の実行手順](../benchmarks/Competitors/README.ja.md)に従い、リリースの作業記録から結果をたどれるようにします。配布用ワークフローは競合比較を実行しません。

## タグから配布候補を作る

[配布用ワークフロー](../.github/workflows/release-package.yml) は、検証済みのコミットを指す既存のタグと、同じタグの添付物がない下書きを対象にします。実行には配布に関する判断が必要です。タグ名は `v0.4.0` のように `v` と ドットで区切った 3 個の整数を使います。開発版の `-alpha.1` などの接尾辞は受け付けません。下書きの `target_commitish` には、タグが指すコミットの完全な SHA を指定します。

1. [作成スクリプト](../eng/pack.py) が変更のない作業ツリー、タグのコミット、パッケージの版と登録情報を照合し、各ファイルを一度だけ作ります。
2. 本体を別のアプリから .NET 10、.NET 11、Linux x64 Native AOT で使い、実行結果を比較します。検証前後の SHA-256 が一致することを確かめます。
3. リモートのタグと下書きを再確認し、検査済みの全ファイルを下書きに添付して、再ダウンロードした内容と比較します。既存の添付物を上書きしません。SHA-256 は実行結果の概要で参照できます。
4. 公開の判断は別に行います。公開後はダウンロードしたファイルの SHA-256 と記録を照合します。

6 個を配布するタグでは、開発版と同じ導入検査も実行します。リリースノートには、実行結果の概要にある `**SHA-256**` の行を転記します。これは上記の依存順で、各行を「小文字の SHA-256、空白 2 個、ファイル名、LF」とした一覧全体の SHA-256 です。v0.4.0 など従来のタグには本体ファイルの SHA-256 を使います。一部の添付に失敗した場合は下書きを確認し、添付物がない状態で再実行します。

以下は本体ファイルとその個別の SHA-256 を照合する手順です。履歴を含むリポジトリでタグをチェックアウトし、Release でビルドします。下書きと公開後の両方でファイルを取得し、その都度 2 行目を実行します。環境変数 `PACKAGE` には取得したファイルのパス、`SHA256` には配布用ワークフローに記録された値を指定します。タグ、ビルド結果、埋め込んだ Source Link の情報、README のリンクをオフラインで照合します。

```sh
dotnet build src/StructuralView -c Release
python eng/dev.py check release "$PACKAGE" --sha256 "$SHA256"
```

配布物を確認したら、[利用中の版に合う移行手順](compatibility.ja.md)に進めます。
