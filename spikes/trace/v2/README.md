# 開発要件と変更影響の確認

**採用案は YAML の関係モデル v1 と、既存の登録からの自動照合。** 構文上の一致は調査の候補に限る。過去6件の PR で上位3件の推薦が拾えたのは、実際に変更したテストプロジェクト延べ11件のうち4件だった。推薦結果でテストを省略したり、無関係と判定したりしない。

このディレクトリが spike の現行版。親ディレクトリは StrictDoc 比較時の実験記録で、同期しない。製品の仕様や採否は確定していない。既存の概念設計、Pages、コード、テストはそのまま参照する。

## AI による更新と閲覧

リポジトリのルートで Python 3.12 の仮想環境を使用する。既存の quick や CI に追加の依存を持ち込まない。

```sh
python -m pip install -r spikes/trace/v2/requirements.txt
python eng/dev.py trace
python eng/dev.py trace --case 49
python eng/dev.py trace --base HEAD
python eng/dev.py trace --view > trace-view.md
python spikes/trace/v2/test_trace.py
```

1. 変更前に利用例番号で目的・設計・確認先を取得する。文書化されていない例は intent が空になる。仕様がないとは判断しない。
2. 合意した目的や制約が変わるときだけ [knowledge.yaml](knowledge.yaml) を修正する。実装変更だけなら YAML の更新は不要。確認済みの事項には、合意を確認できる Issue や PR の URL を source に記入する。公開リポジトリに非公開の会話を転記しない。
3. --base に作業開始時のコミットを指定する。HEAD は手元の未コミット差分に使う。変更前後の例番号が同じでも本文の意味は確認する。出力はパス別。registered_file は登録済みのファイル単位、candidate_cases は名前による推測、api_in_file は同じファイル内の宣言、review_tests は確認候補。未登録のパスは unmapped として残る。未追跡ファイルは git diff の対象外。モデル導入以前の版には旧モデルがない。
4. 対応が切れたら検査が先に停止する。元の要求と変更した操作を確認し、番号やリンクの機械的な差し替えを避ける。通常の API・サイト・契約検査は別途実行する。Markdown ビューは必要時のみ生成し、コミットしない。

## データモデル v1

[JSON Schema](schema.json) が項目の形を、[検査コード](trace_v2.py) が関係と参照先を規定する。ID は階層やファイル位置から独立させる。関係は下流側だけに保存する。

| 種類 | 直接記録する内容 | 関係 |
|---|---|---|
| G 目的 | 期待する成果 | 任意で contributes_to → G |
| U 利用場面 | 達成したい操作と既存の例番号 cases | contributes_to → G |
| R 要件 | 守る振る舞い。品質条件もここに置く | derived_from → U |
| A 設計 | 実現方式と公開型.メンバーの組 api | satisfies → R |
| D 設計判断 | その方式を選んだ理由 | explains → A |

同種の要素に対して part_of は全体と部分、refines は抽象と具体を示す。循環は禁止する。分解関係だけでは直接の要件充足とみなさない。origin は inferred または confirmed。全12項目は既存の例17・48・49からの推定で、承認済み要件と区別した。例49は ByKey を使うが、この例で保証したい主題は非表示件数なので、キーの要件を例49から導出しない。

この版は既存実装のうち例と API が存在する範囲を扱う。未着手の機能や公開 API を持たない内部設計を登録するために架空の参照を作らない。未実現の要求を扱う際は状態と必須条件を別途設計する。

## 自動照合の範囲

- 日英の利用場面表、Samples.cs の配列順、CaseNN.cs の名前空間と Run、検証ファイルの対応を49例で照合した。48例は構文木で UseCase.Verified の呼び出しを検出。例39は Python の verify_usage 関数を確認した。実行成功や呼び出し経路の保証は含まない。
- 設計に指定した公開メンバー5組の宣言位置と利用箇所候補を検索する。固定のソースパス・行番号・期待値文字列は YAML に持たない。49例のうち34例にいずれかの名前が現れた。型解決やオーバーロードの決定は行わない。テストファイル内の複数例はまとめて確認する。
- 3ファイルの同時変更を試した。HiddenChangeCount の代入を 0 にすると例31と49、例17の入力変更では例17、R-HIDE の肯否反転では変更前後とも例49を提示した。肯否の正しさは自動判定できない。試験用の変更は戻した。

## 過去 PR での評価

[評価計画](protocol.md)を先にコミットした。基準版に Playground がないため、現行の登録照合とは別に C# 識別子による推薦を測った。[対象版と入力パス](revisions.json)を基に、各 PR の src の変更前後と基準版の Program.cs を構文解析した。[予測の固定](https://github.com/Immutive/StructuralView/commit/1419810451ab25e7987df872ebfa4d25ae550263f0546b5f56e5215badd10d74)後に、[実変更先](labels.json)と[照合](scores.json)した。変更パス一覧は取得時にテスト側も含むが、推薦処理には src のパスだけを渡した。題名で選んだ標本で、独立した盲検試験ではない。

| PR | 全候補 | 上位3件の一致数 / 実変更数 | 上位3件から漏れたプロジェクト |
|---|---:|---:|---|
| [76](https://github.com/Immutive/StructuralView/pull/76) | 13 | 0 / 1 | GraphRegression |
| [79](https://github.com/Immutive/StructuralView/pull/79) | 13 | 1 / 3 | AotSmoke、ViewKeys |
| [83](https://github.com/Immutive/StructuralView/pull/83) | 13 | 1 / 2 | SelectionContracts |
| [86](https://github.com/Immutive/StructuralView/pull/86) | 13 | 0 / 2 | ChangeReuse、AotSmoke |
| [90](https://github.com/Immutive/StructuralView/pull/90) | 15 | 1 / 1 | なし |
| [118](https://github.com/Immutive/StructuralView/pull/118) | 15 | 1 / 2 | ChangeReuse |

全件確認の82件から18件に候補を78.0%削減すると、適合率は4/18（22.2%）、再現率は4/11（36.4%）。全変更先を拾ったのは1 PR。新規プロジェクトと Program.cs の欠損は0。#76 では Zip、Item、Second など共通語が上位に現れた。#83 の ArrayVisits.cs のように Program.cs 以外で変更されるテストもある。次の比較では全テストファイルと型解決済みの参照を使い、新しい PR で評価する余地がある。

実変更は必要な確認範囲の代理指標。変更しなかったテストにも実行価値はある。AI モデル自身の判断精度、長期間の保守工数、現行49例の意味的な網羅率は測っていない。

## 検証コストと再現

Linux、Python 3.12.16。GitHub から対象ファイルを抽出した作業用コピーで計測。起動込み、各1回の予備実行後7回の中央値。全リポジトリや CI での所要時間ではない。

| コマンド | 中央値 | 各回のミリ秒 |
|---|---:|---|
| trace | 277 ms | 319.5, 337.8, 298.6, 276.7, 237.0, 253.0, 277.4 |
| trace --case 49 | 233 ms | 247.5, 232.6, 239.5, 228.5, 228.6, 229.1, 241.4 |
| trace --base HEAD（差分なし） | 245 ms | 245.4, 297.2, 226.1, 283.0, 239.0, 229.3, 247.2 |

過去版は GitHub から指定 SHA のファイルを取得し、replay.py の --snapshots で再実行して一致を確認した。下記は同じ SHA のオブジェクトが揃う Git クローン用。マージ方法によっては PR の head を別途取得する。Git 直接読み込み経路は今回未実行。採点のみなら保存済み predictions.json を指定できる。

```sh
python spikes/trace/v2/replay.py > replayed.json
python spikes/trace/v2/replay.py --score replayed.json
python spikes/trace/v2/replay.py --score spikes/trace/v2/predictions.json
```
