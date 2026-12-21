# `Immutive.Invariants 0.4.0-qa.gdcf82a075792`

開発候補の検証記録。公開承認や全機能の保証を示すものではありません。

- OS / SDK / 対象　`Linux x86_64` / `11.0.101` / `net10.0, net11.0`
- Commit　`dcf82a0757924fbbe45770bd74dd5102597194898466747029941fa32d34b06a`
- nupkg　49,547 B
- SHA-256　`19155d56d2074cd38ce7977ad9ff35846b3592908d3bbecd2a00132b2cf6d4ad`

## 実施した検査

| 項目 | 結果 | 根拠 |
|---|---|---|
| `tests` | 合格 | `tests/InvariantsContracts + eng/verify_invariants.py 診断の肯定・否定例` |
| `consumer` | 合格 | `実 nupkg を隔離復元。40 型の作成、境界値と拒否結果を両実装で検査` |

## カバレッジ

| 対象 | 行 | 分岐 |
|---|---:|---:|
| `runtime-net10.0` | 66 / 80 (82.50%) | 61 / 78 (78.21%) |
| `runtime-net11.0` | 66 / 80 (82.50%) | 61 / 78 (78.21%) |

## 測定結果

| 指標 | 値 | 単位 |
|---|---:|---|
| `paired_build_ratio` | 1.04099 | `x` |
| `paired_build_min` | 1.01602 | `x` |
| `paired_build_max` | 1.09409 | `x` |
| `hand_build` | 1150.471 | `ms` |
| `generated_build` | 1206.881 | `ms` |
| `hand_dll` | 46080 | `B` |
| `hand_il` | 16327 | `B` |
| `consumer_dll` | 46592 | `B` |
| `consumer_il` | 16647 | `B` |
| `generated_source` | 64640 | `B` |
| `generated_files` | 40 | `files` |
| `unchanged_paired_build_ratio` | 1.02628 | `x` |
| `unchanged_paired_build_min` | 0.90064 | `x` |
| `unchanged_paired_build_max` | 1.30231 | `x` |
| `unchanged_hand_build` | 757.116 | `ms` |
| `unchanged_generated_build` | 747.442 | `ms` |
| `model_paired_build_ratio` | 1.05955 | `x` |
| `model_paired_build_min` | 0.93119 | `x` |
| `model_paired_build_max` | 1.07379 | `x` |
| `model_hand_build` | 793.461 | `ms` |
| `model_generated_build` | 824.162 | `ms` |
| `unrelated_paired_build_ratio` | 0.99332 | `x` |
| `unrelated_paired_build_min` | 0.84317 | `x` |
| `unrelated_paired_build_max` | 1.22411 | `x` |
| `unrelated_hand_build` | 822.769 | `ms` |
| `unrelated_generated_build` | 814.746 | `ms` |

## 条件・未確認範囲

- `未公開の開発候補。`
- `行・分岐は単独契約テストで計測したランタイムだけ。生成器・Analyzer・生成先・実行時性能は未計測。`
- `増分は同じソース、1型のプロパティ名、無関係なファイルの列挙値の3条件。DLL と実行結果を時間外に確認。`
- `サイズと時間は net10.0 Release、整数3項目・1制約の 40 型。確認コードを含む利用側 DLL 内に IL を含む。`
- `復元と生成ファイル書き出しを除外。対ごとの生成版時間 / 手書き版時間の中央値（6 対、交互順）。`
- `手書き版は同じランタイムでアナライザーを除外。比率は実測であり理論下限や速度保証ではない。`
