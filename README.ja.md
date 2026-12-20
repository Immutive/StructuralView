# StructuralView

**Define once. View anywhere.**

[English](README.md) ・ [公式サイト](https://immutive.github.io/StructuralView/ja/) ・ [利用ガイド](https://immutive.github.io/StructuralView/ja/docs/) ・ [Playground](https://immutive.github.io/StructuralView/ja/playground/)

StructuralView は、不変の C# モデルの構造を一度定義し、値の読み取り、表やツリーへの変換、比較、編集、検証に共通のスキーマを使うライブラリです。公開版では、同じ定義から差分と多言語レポートを作れます。開発版では、[構築済みのモデルを検証](https://immutive.github.io/StructuralView/ja/docs/editing/#構築済みのモデルを検証する)したり、同じキーで対象を選んで[下書きを編集・比較](https://immutive.github.io/StructuralView/ja/docs/editing/)したりできます。元の値はそのまま残ります。

[日英のレポートと差分を作る](https://immutive.github.io/StructuralView/ja/docs/quick-start/) ・ [図で見方を変える](https://immutive.github.io/StructuralView/ja/docs/concepts/) ・ [C# でスキーマを定義する](https://immutive.github.io/StructuralView/ja/docs/first-schema/) ・ [キーと位置で比べる](https://immutive.github.io/StructuralView/ja/playground/?case=48&value=50) ・ [導入を検討する](https://immutive.github.io/StructuralView/ja/docs/adoption/)

<details>
<summary>12 秒の操作例を見る</summary>

![単価を編集し、数量を選択。英語のツリーと Markdown に切り替える操作例](site/assets/media/playground.ja.gif)

</details>

## 公開版を追加する

.NET 10 または 11 の SDK を使い、プロジェクトのディレクトリで [NuGet.org の v0.4.0](https://www.nuget.org/packages/Immutive.StructuralView/0.4.0) を追加します。

```sh
dotnet package add Immutive.StructuralView --version 0.4.0
```

[ローカルフォルダーから追加する](https://immutive.github.io/StructuralView/ja/docs/overview/#公開版を追加する) ・ [ID で照合する演習](https://immutive.github.io/StructuralView/ja/docs/package-usage/) ・ [配布物とリリースノート](https://github.com/Immutive/StructuralView/releases/tag/v0.4.0)

[v0.3.0 からの更新](https://immutive.github.io/StructuralView/ja/docs/compatibility/#v030-から更新する) ・ [ソースからのビルド](https://immutive.github.io/StructuralView/ja/docs/overview/#ソースからパッケージを作る) ・ [オフライン用ガイド](docs/README.ja.md) ・ [サイトを手元で動かす](site/README.ja.md) ・ [進捗](https://github.com/Immutive/StructuralView/issues/16)

[MIT License](LICENSE) ・ Copyright (c) 2026 Immutive
