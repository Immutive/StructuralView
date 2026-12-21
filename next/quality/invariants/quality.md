# `Immutive.Invariants 0.4.0-qa.g84f3be3814fb`

開発候補の検証記録。公開承認や全機能の保証を示すものではありません。

- OS / SDK / 対象　`Linux x86_64` / `11.0.101` / `net10.0, net11.0`
- Commit　`84f3be3814fb08c4920fc485d2a69b3fb6526dbccc3b16169d0a75a86c836fbd`
- nupkg　49,123 B
- SHA-256　`82fbf548508322dd8a8bc53032c12410b27e21150d3fed298fb68b567216a472`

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
| `paired_build_ratio` | 1.0064 | `x` |
| `paired_build_min` | 0.95974 | `x` |
| `paired_build_max` | 1.09412 | `x` |
| `hand_build` | 1162.812 | `ms` |
| `generated_build` | 1179.107 | `ms` |
| `hand_dll` | 46080 | `B` |
| `hand_il` | 16327 | `B` |
| `consumer_dll` | 46592 | `B` |
| `consumer_il` | 16647 | `B` |
| `generated_source` | 64640 | `B` |
| `generated_files` | 40 | `files` |
| `unchanged_paired_build_ratio` | 1.00327 | `x` |
| `unchanged_paired_build_min` | 0.97628 | `x` |
| `unchanged_paired_build_max` | 1.03519 | `x` |
| `unchanged_hand_build` | 783.977 | `ms` |
| `unchanged_generated_build` | 787.244 | `ms` |
| `model_paired_build_ratio` | 1.01317 | `x` |
| `model_paired_build_min` | 0.93506 | `x` |
| `model_paired_build_max` | 1.04475 | `x` |
| `model_hand_build` | 883.688 | `ms` |
| `model_generated_build` | 879.532 | `ms` |
| `unrelated_paired_build_ratio` | 0.99609 | `x` |
| `unrelated_paired_build_min` | 0.94991 | `x` |
| `unrelated_paired_build_max` | 1.07411 | `x` |
| `unrelated_hand_build` | 868.599 | `ms` |
| `unrelated_generated_build` | 867.916 | `ms` |

## 条件・未確認範囲

- `未公開の開発候補。`
- `行・分岐は単独契約テストで計測したランタイムだけ。生成器・Analyzer・生成先・実行時性能は未計測。`
- `増分は同じソース、1型のプロパティ名、無関係なファイルの列挙値の3条件。DLL と実行結果を時間外に確認。`
- `サイズと時間は net10.0 Release、整数3項目・1制約の 40 型。確認コードを含む利用側 DLL 内に IL を含む。`
- `復元と生成ファイル書き出しを除外。対ごとの生成版時間 / 手書き版時間の中央値（6 対、交互順）。`
- `手書き版は同じランタイムでアナライザーを除外。比率は実測であり理論下限や速度保証ではない。`
