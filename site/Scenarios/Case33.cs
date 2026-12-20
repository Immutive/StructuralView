// Input: Delivery zone | 配送地域の番号
// Try: Check the Japanese fee label and its validation message before reading a fee. See which name appears when the label is missing. | 送料を読む前に、日本語の項目名と検証メッセージの不足を調べます。項目名の代わりに表示される名前も確認します。
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Immutive.StructuralView;

namespace Scenarios.Case33;

[StructureDisplayResource(typeof(Example))]
internal sealed record Delivery([property: Range(1, 9999)] int Cost);

public static class Example
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Delivery))]
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Delivery metadata is preserved.")]
    public static string Run(int input)
    {
        // This example deliberately omits the zone-specific resource file.
        // この例では地域別のリソースファイルを意図的に省いています。
        var label = new StructureResourceKey(typeof(Example), $"Zone{input}_Fee");
        var schema = StructureSchema.Define<Delivery>("delivery", b =>
            b.WithDisplayDefaults(new(), label).Scalar(nameof(Delivery.Cost), x => x.Cost, label: label.GetString));

        var ja = CultureInfo.GetCultureInfo("ja");
        var missing = schema.GetMissingTranslations(ja).Single();
        var all = schema.GetMissingTranslations(ja, includeValidation: true);
        var message = all.Single(key => key != label);
        if (!(missing == label) || message.Key != "Delivery_Cost_Range")
            throw new InvalidOperationException("Unexpected missing translation.");
        var screen = schema.Read(new Delivery(1200)).ForDisplay(new StructureStyle { UICulture = ja });
        var fee = screen.Values.Single();
        return $"Missing (ja)   {missing.Key}, {message.Key}\nFallback   {fee.Name} = {fee.Text}";
    }
}
