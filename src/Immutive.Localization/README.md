# Immutive.Localization — extraction prototype

Not a released or supported package. See [#269](https://github.com/Immutive/StructuralView/issues/269).

An independent .resx runtime with no dependency on StructuralView or Invariants.
The candidate shares the existing runtime source in `src/Inputs/ResourceText.cs`; Invariants delegates ordered template lookup to that source. Existing product packages still link the runtime, so the seven-package release candidate needs no new package dependency. Moving the shared source to this project and using package references is a subsequent decision.

```csharp
var ja = CultureInfo.GetCultureInfo("ja");
var label = ResourceResolver.GetText(typeof(Resources), "Peak_Area", ja);
var template = ResourceResolver.FindTemplate(typeof(Resources), ja,
    "Peak_Area_Range", "Peak_Range", "Range");
```

Keys are resolved in priority order within each culture, before trying the next parent. Literal labels preserve whitespace; templates skip whitespace. The resource type identifies the resource set. The exact-language option is for audit callers; this is not a full translation audit or formatting/metadata library. See the paired check under `eng/localization-poc`.

## 日本語

未公開の抽出試作。StructuralView/Invariants に依存しない .resx 解決を実証する。翻訳テンプレートは要求言語内の候補を優先し、親言語に移る。空白ラベルは保持、空白テンプレートは欠損として扱う。既存製品は同じソースをリンクするため、現時点では配布依存を変更しない。型・メンバーの宣言、生成器、遅延テキスト、書式検査は後続の採否判断で扱う。既存製品の独立パッケージ参照への切替は実証後に判断する。
