## 性能比較 / Performance · no-baseline

測定条件　`invariants-40-v1`

比較元　https://github.com/Immutive/StructuralView/actions/runs/50818103070

| 指標 | 単位 | 前回 | 今回 | 要確認の増加率 | 上限 | 判定 |
|---|---|---:|---:|---:|---:|---|
| consumer_dll | B | 46592 | 46592 | 0% | — | ok |
| consumer_il | B | 16647 | 16647 | 0% | — | ok |
| generated_source | B | 64640 | 64640 | 0% | — | ok |
| model_paired_build_ratio | x | — | 1.05955 | 15% | — | no-baseline |
| paired_build_ratio | x | 1.0437 | 1.04099 | 15% | — | ok |
| unchanged_paired_build_ratio | x | — | 1.02628 | 15% | — | no-baseline |
| unrelated_paired_build_ratio | x | — | 0.99332 | 15% | — | no-baseline |

review は再測定、no-baseline は比較不能。fail は上限超過。
