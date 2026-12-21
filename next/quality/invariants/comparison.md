## 性能比較 / Performance · ok

測定条件　`invariants-40-v1`

比較元　https://github.com/Immutive/StructuralView/actions/runs/50900383329/attempts/1

| 指標 | 単位 | 前回 | 今回 | 要確認の増加率 | 上限 | 判定 |
|---|---|---:|---:|---:|---:|---|
| consumer_dll | B | 46592 | 46592 | 0% | — | ok |
| consumer_il | B | 16647 | 16647 | 0% | — | ok |
| generated_source | B | 64640 | 64640 | 0% | — | ok |
| model_paired_build_ratio | x | 1.0093 | 1.01128 | 15% | — | ok |
| paired_build_ratio | x | 0.99184 | 0.99867 | 15% | — | ok |
| unchanged_paired_build_ratio | x | 0.99953 | 0.99405 | 15% | — | ok |
| unrelated_paired_build_ratio | x | 1.03909 | 1.01034 | 15% | — | ok |

review は再測定、no-baseline は比較不能。fail は上限超過。
