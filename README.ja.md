# StructuralView

> **開発先を移行しました。** StructuralView / Invariants の[コード](https://github.com/Immutive/Immutive/tree/main/products/StructuralView)・[新規 Issue と PR](https://github.com/Immutive/Immutive/issues)・[今後の計画](https://github.com/Immutive/Immutive/issues/8)は Immutive/Immutive で管理しています。このリポジトリには移行前の記録と公開済みの配布物を残します。

**Define once. View anywhere.**

[English](README.md) ・ [チュートリアル](https://immutive.github.io/StructuralView/ja/) ・ [ガイド](https://immutive.github.io/StructuralView/ja/concepts/) ・ [API](https://immutive.github.io/StructuralView/ja/api/)

StructuralView は、不変の C# モデルの構造を一度定義し、値の読み取り、比較、ツリーや表の表示、[多言語レポートの作成](https://immutive.github.io/StructuralView/ja/display/#language)に同じスキーマを使えるライブラリです。開発版では、元の値を残したまま[下書きを編集](https://immutive.github.io/StructuralView/next/ja/editing/)し、[入力を検証](https://immutive.github.io/StructuralView/next/ja/editing/#validate)できます。

公式サイトでは v1.0 の公開まで開発版を案内します。点の一覧を使って、スキーマの定義から[ID による選択](https://immutive.github.io/StructuralView/ja/selection/)と[変更の比較](https://immutive.github.io/StructuralView/ja/comparison/)まで試せます。

開発候補の [Invariants 品質報告](https://immutive.github.io/StructuralView/next/ja/invariants/#quality) には、生成コードのサイズ、ビルド時間と検査範囲を掲載します。

## 公開版を追加する

.NET 10 または 11 の SDK を使い、プロジェクトのディレクトリで [NuGet.org の v0.4.0](https://www.nuget.org/packages/Immutive.StructuralView/0.4.0) を追加します。

```sh
dotnet package add Immutive.StructuralView --version 0.4.0
```

[ローカルフォルダーから追加する](https://github.com/Immutive/StructuralView/blob/v0.4.0/docs/overview.ja.md#公開版を追加する) ・ [ID で照合する演習](https://github.com/Immutive/StructuralView/blob/v0.4.0/docs/package-usage.ja.md) ・ [配布物とリリースノート](https://github.com/Immutive/StructuralView/releases/tag/v0.4.0)

[v0.3.0 からの更新](https://github.com/Immutive/StructuralView/blob/v0.4.0/docs/compatibility.ja.md#v030-から更新する) ・ [ソースからのビルド](https://github.com/Immutive/StructuralView/blob/v0.4.0/docs/overview.ja.md#ソースからパッケージを作る) ・ [オフライン用ガイド](docs/README.ja.md) ・ [サイトを手元で動かす](website/operations.ja.md) ・ [進捗](https://github.com/Immutive/StructuralView/issues/16)

[MIT License](LICENSE) ・ Copyright (c) 2026 Immutive
