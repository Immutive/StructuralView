# 配布前に行う追加の検査

[English](assurance.md) ・ [ガイド一覧](README.ja.md)

[通常の検証](verification.ja.md)と[比較規則の検査](quality.ja.md)に加え、ビルド環境や使い方が変わっても結果を再現できるかを調べます。

v0.4.0 は[配布コミットの検証](https://github.com/Immutive/StructuralView/actions/runs/50187293959)でジョブの集計と成果物を、[タグからのビルド](https://github.com/Immutive/StructuralView/actions/runs/50188034954)でパッケージの検査を確認できます。成果物には保存期限があります。下表のカバレッジは下限です。実測値は該当ジョブで確認します。参照実装の成功から分かるのは課題を解けることまでです。読者がどこで迷うかは、初見の人に試してもらって確かめます。

## 普段の変更で確認する範囲

| 調べること | 確認方法 | 検査の限界 |
|---|---|---|
| 定義から表示まで同じ結果を得られるか | [利用場面と回帰テスト](use-cases.ja.md)、[公開型の一覧](public-types.ja.md)、小さい入力の全列挙、途中停止・並行利用・例外と弱参照 | 実行した組み合わせが対象です。任意の入力を列挙したものではありません |
| 同じ誤りを実装と期待値で共有していないか | [数学モデル、入力生成、変異テスト](quality.ja.md)、左右を入れ替えた比較 | 証明できるのは数学モデル内の性質です |
| 新規の利用者が例を実行できるか | ガイドのプログラムと実際の結果を照合し、.NET 10 と 11 ごとに HTML を作成。別の DLL にある翻訳も確認 | 本文の説明や初見での使いやすさは別途確認します |
| 配布したバイナリと資料が一致するか | [検証済みパッケージの照合](../eng/verify_distribution.py)、別作業ツリーでの再ビルド、[互換性](compatibility.ja.md) | ZIP の日時や NuGet が生成する内部の識別子は比較しません |
| 更新で処理が遅くなったか | [結果・時間比・割り当ての上限](../benchmarks/README.ja.md)、新旧パッケージの対測定 | 測定した入力や実行環境以外での性能は保証しません |

[Verify](../.github/workflows/verify.yml) は Linux と Windows で通常検査を実行します。Linux の `usage` の成果物には、実行した C# と標準出力を並べた HTML と、版をまたぐ測定結果が入ります。変異検査、形式検証、カバレッジ、性能の出力はジョブごとに保存します。通常の検証に使うテスト用ツールや比較用パッケージは配布物に入りません。

### コンソール全体のカバレッジ

Linux で `python3 eng/qa/console_coverage.py` を実行します。通常のテスト用コンソール 14 本を各ランタイムで起動し、Coverlet 6.0.4 で本体と生成器の結果をランタイムごとにまとめます。対象ファイルと利用場面の実行報告も照合します。パッケージの導入、Native AOT、別プロセスで動くコンパイラー、[xUnit 側の計測](quality.ja.md)はこの集計に含めません。各集計には重複する箇所があるため、割合は合算できません。

通常のコンソールで実測したカバレッジを基に、ランタイムごとに次の下限を設けます。各項目を別々に検査します。下限を満たす場合も、新しく増えた未実行の分岐をジョブの集計から確認してください。

| 対象 | 行 | 分岐 |
|---|---:|---:|
| 本体 | 90% | 80% |
| 生成器 | 95% | 85% |

### 成果物をもう一度作る

作業ツリーに変更のないコミットで以下を実行します。リポジトリのルートから、まだ使用していない出力先を指定します。

```sh
dotnet pack src/StructuralView -c Release -warnaserror -o artifacts/candidate
python3 eng/check_rebuild.py artifacts/candidate/*.nupkg
```

二つの作業ツリーで、本体と生成器の DLL、XML ドキュメント、パッケージ情報、同梱の README と LICENSE の SHA-256 が一致するかを調べます。生成物の欠損や実行漏れを検出する仕組み自体は `python3 -m unittest discover -s eng` と `python3 -m unittest discover -s eng/qa` で検査します。

### 初見の人が同じ選択を復元できるか

[課題](../eng/first-use/task.ja.md)と、[利用ガイド](package-usage.ja.md)か[別プロジェクト向けの手順](../skills/structuralview/SKILL.ja.md)のどちらか一方だけを、独立した作業場所で読んでもらいます。最初に書いた `Answer.cs`、参照した資料、迷った点を記録します。両者の条件をそろえ、他の初稿や検査コードを先に見せません。

```sh
python3 eng/first-use/score.py artifacts/candidate/*.nupkg
python3 eng/first-use/score.py artifacts/candidate/*.nupkg --answer Answer.cs
```

最初のコマンドは [参照実装](../eng/first-use/Reference.cs) が成功し、設定に余分な文字を付けた実装が拒否されることを確認します。CI ではこの検査を使います。後者は指定したコードも実行します。レビュー済みのコードを、秘密情報がなくネットワーク接続を必要としない隔離環境で実行してください。スクリプト自体にサンドボックス機能はありません。

[採点項目](../eng/first-use/Score.cs)は、標準の保存形式との相互復元、異なるキー、並べ替え、選択外の変更、変更なし、未入力、欠損です。初稿の成否と資料のわかりやすさは別々に記録します。特定の回答の成否から、すべての利用者の成功率は推定できません。

### 新旧のパッケージを同じ入力で測る

公開済みの [v0.2.0](https://github.com/Immutive/StructuralView/releases/tag/v0.2.0) の nupkg を `artifacts/baseline` に置き、[SHA-256 を確認](distribution.ja.md#v020-の基準を照合する)した上で、前述の候補版と比較します。各フォルダーの nupkg は 1 個にします。

v0.2.0 を固定すると、同じ利用側の処理を繰り返し測れます。差はこの基準からの変化です。直近の変更による影響を調べるには、対象の 2 コミットを同じ環境で測ります。

```sh
python3 eng/paired/run.py artifacts/baseline/*.nupkg artifacts/candidate/*.nupkg --quick
python3 eng/paired/run.py artifacts/baseline/*.nupkg artifacts/candidate/*.nupkg
```

[計測用の注文](../eng/paired/Program.cs)は変更なし、先頭だけ、末尾だけ、間隔を空けた変更、全件変更です。値、キー、項目、件数、変更の有無を事前に確認します。生成と Reflection、単価だけを選んだ場合の件数と最初の変更の有無を測ります。各プロセス内で予備実行後に 5 標本の中央値を求めます。実行順を組ごとに逆にし、同じ条件の結果と時間比、割り当てを `artifacts/paired` に記録します。短縮版は 32 件で 2 組、通常版は 128・1,024・4,096 件で 6 組です。版間の比率は調査用です。通常の性能ゲートとは区別します。

PR と `main` への push は短縮版、手動での Verify は通常版を実行します。どちらも外部の比較用パッケージを復元しません。

### 他の実装との比較

[競合比較](../benchmarks/Competitors/README.ja.md)ではソースから生成したライブラリを使い、差分と計算項目の結果、時間、割り当て量を Git に残します。

候補の nupkg 自体に対して外部 4 製品との照合を試す場合は、上記の `eng/paired/run.py` に `--external` を付けます。明細キーは[各製品の設定](../eng/paired/External.cs)と[属性](../eng/paired/Program.cs)で指定します。この追加の照合は手動のローカル実行専用です。`*-probes-external.tsv` は一度の試行で、外部製品の時間を版間の比率には含めません。単価を照合できない条件は `incomparable`、資源上限で省いた条件は `budget` と記録します。

倍率を読むときは[各操作で得られる結果](../benchmarks/Competitors/README.ja.md)をそろえて比較します。
