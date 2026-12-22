# `Immutive.Invariants 0.4.0-qa.g5a9c80ac747e`

開発候補の検証記録。公開承認や全機能の保証を示すものではありません。

- OS / SDK / 対象　`Linux x86_64` / `11.0.101` / `net10.0, net11.0`
- Commit　`5a9c80ac747e6074eaf8fb73b40663b8b6047cd623a248820c3e9eb9a1fb6384`
- nupkg　49,087 B
- SHA-256　`63f8a48187da2d097e1d6026ac84dd44c2342d26eb4f5c9a88773d7a81645bfb`

## 実施した検査

| 項目 | 結果 | 根拠 |
|---|---|---|
| `tests` | 合格 | `tests/InvariantsContracts + eng/verify_invariants.py 診断の肯定・否定例` |
| `consumer` | 合格 | `実 nupkg を隔離復元。40 型の作成、境界値と拒否結果を両実装で検査` |

## カバレッジ

| 対象 | 行 | 分岐 |
|---|---:|---:|
| `runtime-net10.0` | 63 / 80 (78.75%) | 53 / 70 (75.71%) |
| `runtime-net11.0` | 63 / 80 (78.75%) | 53 / 70 (75.71%) |

## 測定結果

| 指標 | 値 | 単位 |
|---|---:|---|
| `paired_build_ratio` | 0.99246 | `x` |
| `paired_build_min` | 0.8684 | `x` |
| `paired_build_max` | 1.08065 | `x` |
| `hand_build` | 1017.317 | `ms` |
| `generated_build` | 991.86 | `ms` |
| `hand_dll` | 46080 | `B` |
| `hand_il` | 16327 | `B` |
| `consumer_dll` | 46592 | `B` |
| `consumer_il` | 16647 | `B` |
| `generated_source` | 64640 | `B` |
| `generated_files` | 40 | `files` |
| `unchanged_paired_build_ratio` | 0.99384 | `x` |
| `unchanged_paired_build_min` | 0.98826 | `x` |
| `unchanged_paired_build_max` | 1.02314 | `x` |
| `unchanged_hand_build` | 835.359 | `ms` |
| `unchanged_generated_build` | 832.217 | `ms` |
| `model_paired_build_ratio` | 1.00146 | `x` |
| `model_paired_build_min` | 0.94252 | `x` |
| `model_paired_build_max` | 1.21588 | `x` |
| `model_hand_build` | 915.521 | `ms` |
| `model_generated_build` | 923.228 | `ms` |
| `unrelated_paired_build_ratio` | 0.97928 | `x` |
| `unrelated_paired_build_min` | 0.91118 | `x` |
| `unrelated_paired_build_max` | 1.06272 | `x` |
| `unrelated_hand_build` | 940.815 | `ms` |
| `unrelated_generated_build` | 928.381 | `ms` |

## 条件・未確認範囲

- `未公開の開発候補。`
- `行・分岐は単独契約テストで計測したランタイムだけ。生成器・Analyzer・生成先・実行時性能は未計測。`
- `増分は同じソース、1型のプロパティ名、無関係なファイルの列挙値の3条件。DLL と実行結果を時間外に確認。`
- `サイズと時間は net10.0 Release、整数3項目・1制約の 40 型。確認コードを含む利用側 DLL 内に IL を含む。`
- `復元と生成ファイル書き出しを除外。対ごとの生成版時間 / 手書き版時間の中央値（6 対、交互順）。`
- `手書き版は同じランタイムでアナライザーを除外。比率は実測であり理論下限や速度保証ではない。`
