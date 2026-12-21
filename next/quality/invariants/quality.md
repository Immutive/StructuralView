# `Immutive.Invariants 0.4.0-qa.gbeae06739964`

開発候補の検証記録。公開承認や全機能の保証を示すものではありません。

- OS / SDK / 対象　`Linux x86_64` / `11.0.101` / `net10.0, net11.0`
- Commit　`beae06739964a1476789203fb26f5327bca7fdcf44dc30f7500b9cd5edb84306`
- nupkg　49,144 B
- SHA-256　`9b003f39472e2546eab8f745bcd635ff4a3005c44441da0994367239d9f31708`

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
| `paired_build_ratio` | 1.0251 | `x` |
| `paired_build_min` | 0.84698 | `x` |
| `paired_build_max` | 1.13397 | `x` |
| `hand_build` | 777.327 | `ms` |
| `generated_build` | 803.24 | `ms` |
| `hand_dll` | 46080 | `B` |
| `hand_il` | 16327 | `B` |
| `consumer_dll` | 46592 | `B` |
| `consumer_il` | 16647 | `B` |
| `generated_source` | 64640 | `B` |
| `generated_files` | 40 | `files` |
| `unchanged_paired_build_ratio` | 0.96301 | `x` |
| `unchanged_paired_build_min` | 0.95284 | `x` |
| `unchanged_paired_build_max` | 1.03988 | `x` |
| `unchanged_hand_build` | 627.573 | `ms` |
| `unchanged_generated_build` | 616.917 | `ms` |
| `model_paired_build_ratio` | 1.02692 | `x` |
| `model_paired_build_min` | 0.89513 | `x` |
| `model_paired_build_max` | 1.1283 | `x` |
| `model_hand_build` | 701.498 | `ms` |
| `model_generated_build` | 714.29 | `ms` |
| `unrelated_paired_build_ratio` | 1.03399 | `x` |
| `unrelated_paired_build_min` | 0.97661 | `x` |
| `unrelated_paired_build_max` | 1.12197 | `x` |
| `unrelated_hand_build` | 689.723 | `ms` |
| `unrelated_generated_build` | 734.599 | `ms` |

## 条件・未確認範囲

- `未公開の開発候補。`
- `行・分岐は単独契約テストで計測したランタイムだけ。生成器・Analyzer・生成先・実行時性能は未計測。`
- `増分は同じソース、1型のプロパティ名、無関係なファイルの列挙値の3条件。DLL と実行結果を時間外に確認。`
- `サイズと時間は net10.0 Release、整数3項目・1制約の 40 型。確認コードを含む利用側 DLL 内に IL を含む。`
- `復元と生成ファイル書き出しを除外。対ごとの生成版時間 / 手書き版時間の中央値（6 対、交互順）。`
- `手書き版は同じランタイムでアナライザーを除外。比率は実測であり理論下限や速度保証ではない。`
