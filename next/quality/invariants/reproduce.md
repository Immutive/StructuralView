# 検証の再現 / Reproduction

Immutive.Invariants · `0.4.0-qa.gdcf82a075792`

Commit　`dcf82a0757924fbbe45770bd74dd5102597194898466747029941fa32d34b06a`

CI　https://github.com/Immutive/StructuralView/actions/runs/50903433743/attempts/1

python3 eng/dev.py check invariants-quality で再測定。照合は対象コミットを ROOT に展開し、実行記録の VERSION と SHA を設定する。報告書とパッケージを同じ場所に保存し、python3 "$ROOT/eng/quality/report.py" verify source.json "Immutive.Invariants.$VERSION.nupkg" . --id Immutive.Invariants --version "$VERSION" --commit "$SHA" を実行。配布版では GitHub Release のファイルを使う。

同一の nupkg と対象コミットのコードを使用。再ビルドでバイト一致は保証されません。
Use the exact tested package and commit. The comparison is advisory unless a maximum is exceeded.
