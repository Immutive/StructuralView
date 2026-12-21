# 検証の再現 / Reproduction

Immutive.Invariants · `0.4.0-qa.g445c1f4871cb`

Commit　`445c1f4871cb3c4ec448de3f037baf2e81d8985f4e13dc9ebc47da46ff8ecdd0`

CI　https://github.com/Immutive/StructuralView/actions/runs/50905885998/attempts/1

python3 eng/dev.py check invariants-quality で再測定。照合は対象コミットを ROOT に展開し、実行記録の VERSION と SHA を設定する。報告書とパッケージを同じ場所に保存し、python3 "$ROOT/eng/quality/report.py" verify source.json "Immutive.Invariants.$VERSION.nupkg" . --id Immutive.Invariants --version "$VERSION" --commit "$SHA" を実行。配布版では GitHub Release のファイルを使う。

同一の nupkg と対象コミットのコードを使用。再ビルドでバイト一致は保証されません。
Use the exact tested package and commit. The comparison is advisory unless a maximum is exceeded.
