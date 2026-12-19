# 開発コマンド

[English](README.md) ・ [エージェントの開発原則](../AGENTS.md) ・ [検証手順](../docs/verification.ja.md)

Python 3.12 と Git を用意し、リポジトリのルートで [dev.py](dev.py) を実行します。途中で失敗すると、次の処理を実行せず非ゼロで終了します。検査の一覧は `python eng/dev.py check --help` で表示できます。

```sh
python eng/dev.py resume
python eng/dev.py trace
python eng/dev.py context --change "HiddenChangeCount"
python eng/dev.py context --path site/Scenarios/Case49.cs
python eng/dev.py check quick
python eng/dev.py check bookmarks --base origin/main
```

| `python eng/dev.py` に続ける指定 | 確認すること |
|---|---|
| `resume` | 開発版、設計の原則、Git の状態、最後のコミットと差分を表示します。Issue と PR は別途照合します。 |
| `trace [--base REF] [--roslyn]` | 目的とコードの関係、整理候補を HTML と JSON に出力します。 |
| `context` | 変更内容、ファイル、Git 差分から設計と検証先を検索します。 |
| `check quick` | [verify.py](verify.py) のビルド前までの検査。Python のテスト、プロジェクト一覧、日英の原稿と実例、必須の準備へのリンク、節の対応を確認します。.NET のビルドは不要です。 |
| `check contracts` | 軽量検査に続いてビルドし、仕様、実行例と配布物を検査します。`--aot` を付けると Linux x64 の Native AOT を検査します。 |
| `check bookmarks --base REF` | 旧ガイドのパス、見出し ID、明示したアンカーを作業中の原稿と照合します。サイト用の Markdown 処理パッケージを使います。 |
| `check site --base REF` | 旧リンクの検査、サイトのビルド、Chromium での操作を順に実行します。[準備と期待結果](../site/README.ja.md) |
| `check browser` | 手元のビルド済みサイトでブラウザー検査を繰り返します。入力を変更したら `check site` で作り直します。 |
| `check release PACKAGE --sha256 HASH` | ダウンロードした配布物を配布用ワークフローの SHA-256、手元のタグと Release ビルドに照合する。[手順](../docs/distribution.ja.md) |
| `check nuget VERSION --sha256 HASH` | GitHub の公開版、タグと配布物を照合する。`--published` を付けると NuGet.org の署名と両 SDK での導入も検査する。[手順](#github-の配布物を-nugetorg-で公開する) |
| `check published` | 公開済み Pages を HTTPS で読み、URL、言語、HEAD との一致を確認してからアプリを操作します。公開処理は行いません。 |
| `check pr NUMBER` | 認証済み GitHub CLI で、作業ツリー、同一リポジトリの main 宛て PR、早送りの可否、競合、最新の Verify を照合します。統合前にレビュー内容と最新のコミットを確認してください。 |

`check bookmarks` と `check site` の `REF` の既定値は手元の `origin/main` です。自動取得はしません。同じ版を指す場合は以前のコミットを指定します。CI は PR の比較元か更新前の main を使います。見出しを変えたら `<a id="old-heading"></a>` で旧リンクを維持できます。両方の原稿を現在の規則で変換するので、URL や見出し ID の生成規則を変える場合は生成済みのサイト同士も照合してください。

`check site` と `check browser` に `--full` を付けると、全入力、検索先、4 種類の画面幅を手元で検査します。通常の CI は Chromium で全例の入力 7 と 33、.NET で全入力を確認します。使いやすさの評価は別途必要です。

## 目的から実装をたどり、廃止の影響を調べる

```sh
python eng/dev.py trace
python eng/dev.py trace --base origin/main
```

日本語の[概念設計](../docs/design.ja.md)と[利用例一覧](../docs/use-cases.ja.md)、コード、テスト、記録済みの期待出力を作業ツリーから読みます。必要な版を手元に用意してから実行します。Git の自動取得、ビルド、テスト実行はありません。標準ライブラリで `artifacts/trace/index.html` と `graph.json` を上書きします。HTML は単体で開けます。未コミットの内容も含むので共有前に確認します。外部リンクは HEAD のファイルを開きます。生成物はコミットしません。

変更影響を署名単位で確認するときは `python eng/dev.py trace --roslyn` を使います。通常の `trace` は SDK を起動しません。追加解析はリポジトリ指定の SDK で .NET 10 Release の本体、掲載例、実務例、内部アクセス権を持つテストをビルドします。テストは実行しません。解析対象のソース・プロジェクト設定や SDK バージョンに応じて結果を再利用します。外部のビルド設定や依存関係を変更した場合は `artifacts/trace/roslyn.json` を削除して再生成してください。

- 例の詳細で案内する名前に一致する静的参照とその他の参照を分けます。公開宣言は XML ドキュメント ID で識別し、モデル側のメソッドは別に表示します。JSON の `evidence=roslyn` は利用元の行番号と参照の種類を持ちます。型の関連やインターフェースの実装も含み、実行は保証しません。
- 整理候補には本体から静的参照が見つからない非公開の通常メソッドとプロパティを表示し、テストからの参照があるものを区別します。仮想メソッドやデバッガー表示用の参照などは除外します。動的参照・暗黙の呼び出し・外部利用・未統合ブランチを確認し、削除前後に検証します。`--base` の比較対象は文書上の関係のみです。

- **調べる**　目的から例を開くか、識別子・ファイル名から逆引きします。例 49 から期待結果、設計、実装参照、例 48 と共通の検証先をたどれます。JSON の `nodes` と `edges` は同じ関係を表します。`evidence` は文書の明記（`document`）、命名規則（`convention`）、同名候補（`name`）を区別します。行番号を含む ID は生成時だけ有効です。公開宣言の候補はコア直下の C# から抽出します。オーバーロードや生成コードは別途確認します。
- **整理する**　変更前に目的や例の「外した場合を試す」を開き、最後の例を失う目的と共有先を確認します。変更後は `--base REF` で変更前のローカルコミットを指定します。名前と例番号を使い、目的・設計の節・利用例名・API 名・検証先との対応が消えた箇所を表示します。改名・移動・番号変更も含みます。省略時は現状だけを調べます。
- **判断する**　直接の参照がなくても、周辺の設計、実務例、外部利用、保存済み設定、互換性、過去の不具合を調べます。記載漏れなら接続を直し、重複なら代替テストが同じ失敗を検出することを確認します。廃止は移行方法とともにレビューします。ツールは削除しません。

候補は失敗扱いにしません。表を解析できない場合や基準版の取得に失敗した場合は非ゼロで終了します。出力日時と終了状態を確認し、以前の成果物を最新の結果と取り違えないでください。

## 設計判断をたどる

`context --change` は日本語のガイドと API 名、公開宣言、Playground の説明から候補をファイルと行番号付きで返します。`--path` はルート相対で複数指定できます。`--base REF` は指定したコミットから作業ツリーまでの追跡ファイルを対象にします。未追跡のファイルは `--path` で指定します。条件は併用できます。候補が出なければ終了コードは 1 です。変更の影響は原文と実装で判断してください。

通常は標準ライブラリだけで最大 1,800 文字を返します。厳密な上限が必要なときだけ、仮想環境で `python -m pip install tiktoken` を実行し、`--budget 1024` を指定します。互換性の調査では 1,536 が目安です。出典を含む出力を o200k_base で計測します。初回は辞書を取得するためネットワークまたはキャッシュが必要です。

`--roslyn` は [サイト検査](../site/README.ja.md)が作る `artifacts/playground-api/members.json` の署名と参照位置も検索します。現在のコードで生成し直してから使います。全利用者や実行経路を網羅するものではありません。

[概念設計](../docs/design.ja.md)から実装にリンクするときは、リンク名にバッククォート付きの識別子を使い、同じ行にテストへのリンクを置きます。`check quick` は識別子の文字列、日英の対応、同じ行で参照した Case と利用場面の表の検証先を照合します。型の解決や説明の正しさは別途確認します。

## GitHub の配布物を NuGet.org で公開する

まず [GitHub Releases で配布](../docs/distribution.ja.md)します。配布に成功した実行で記録した SHA-256 と添付したファイルを使います。次の例は v0.4.0 の照合だけを行います。事前にタグとその履歴を取得してください。

```sh
python eng/dev.py check nuget 0.4.0 --sha256 d6cb7f4b990ee6bccf09df3f6d85e8f336feaba98b1bd2853223fc84dec1a067
```

[NuGet.org ワークフロー](../.github/workflows/nuget.yml)は検証済みの最新の `main` から手動実行します。`version` には先頭の v を除いた版番号、`sha256` には上と同じハッシュ値を指定します。二つの検査では `nuget_user` を空欄にします。

1. **check** は既定の検査です。公開状態、タグ、添付ファイル、ハッシュ、パッケージ ID とビルド元のコミットを照合します。OIDC トークンの発行権限はありません。
2. **publish** は公開を決めたときだけ使います。GitHub の環境 `nuget` で許可するブランチを `main` に限定します。NuGet.org のパッケージ所有者に `Immutive` を選び、[Trusted Publishing ポリシー](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing)にリポジトリ所有者 `Immutive`、リポジトリ `StructuralView`、ファイル名 `nuget.yml`、環境 `nuget` を指定します。対象は `Immutive.StructuralView` に限定し、初回だけ新規パッケージの作成を許可します。`nuget_user` はポリシーを作成した人の NuGet.org プロフィール名です。入力内容は公開されます。キーやメールアドレスは入力しないでください。公開ジョブだけが短期キーを取得し、再照合したファイルをそのまま送信します。
3. **verify-published** は NuGet.org への反映後に使います。署名、署名時の所有者 `Immutive`、ZIP の残りの全ファイルを照合します。両 SDK で空のキャッシュから NuGet.org だけを使って最初の比較を実行します。作業中の版が配布版と一致するときは注文の演習と別プロジェクトからの利用例も実行します。通常のビルドでは取得元だけをローカルに替えて検査します。手元で公開版を確認するには上のコマンドに `--published` を付けます。送信結果が不明な場合は、登録状況を調べてから検査を再実行します。一度公開した ID と版の組み合わせは差し替えられません。

## 合意した名義でコミットする

`git config --local structuralview.agentIdentity "Name <email>"` の名前とメールを合意した値に置き換え、一度だけ実行します。値はバージョン管理の対象外です。Git が使用する名義は変更しません。対象のファイルだけを確認してステージしてください。

```sh
python eng/dev.py check identity
python eng/dev.py commit -m "Check old guide links"
```

空白の誤りと作成者・コミッターの名義を確認してから、Git のフックを有効にしたままコミットします。直後に実効名義と記録された名義を再確認し、ステージした内容と記録されたツリーを照合します。作成後の検査で失敗しても履歴を残します。push を止め、HEAD を確認してください。どのコマンドも push やマージは行いません。

## 検査を追加する

既存の動詞と対象を優先します。入力を再現できるようにし、失敗理由を示して、隣接する正常例と区別するテストを加えます。[旧リンクのテスト](../site/test_bookmarks.py)では、見出しが消えた場合と、ID を残した場合を確かめます。互換性、期待値の採否、配布の判断はレビューに残します。
