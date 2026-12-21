# 検証の再現 / Reproduction

Immutive.Invariants · `0.4.0-qa.gfbe76e7dbbd3`

Commit　`fbe76e7dbbd39caa4a07d294ff4097a9a77ce6e350e19afae04d9152bf108bdd`

CI　https://github.com/Immutive/StructuralView/actions/runs/50908525122/attempts/1

python3 eng/dev.py check invariants-quality で再測定。照合は対象コミットを ROOT に展開し、実行記録の VERSION と SHA を設定する。報告書とパッケージを同じ場所に保存し、python3 "$ROOT/eng/quality/report.py" verify source.json "Immutive.Invariants.$VERSION.nupkg" . --id Immutive.Invariants --version "$VERSION" --commit "$SHA" を実行。配布版では GitHub Release のファイルを使う。

同一の nupkg と対象コミットのコードを使用。再ビルドでバイト一致は保証されません。
Use the exact tested package and commit. The comparison is advisory unless a maximum is exceeded.
