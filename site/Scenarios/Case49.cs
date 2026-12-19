// Input: New unit price of line 7 | 明細 7 の変更後の単価
// Try: Set the price to 50. Exclude shipping from the comparison, then hide it only on screen. Compare the change counts. | 単価を 50 にしてください。送料を比較から外す場合と画面で隠す場合で、件数を比べます。C# の出力は英語です。changes は変更の総数、hidden はそのうち非表示にした件数です。
using Immutive.StructuralView;

namespace Scenarios.Case49;

[GenerateStructureSchema("orders")]
internal sealed record Order(decimal Shipping, Line[] Lines);
internal sealed record Line([property: StructureSchemaKey] int Id, int UnitPrice);

public static class Example
{
    public static string Run(int input)
    {
        var before = new Order(1200m, [new(7, 100)]);
        var after = new Order(1500.50m, [new(7, input)]);
        var schema = Order.StructureSchema;
        var fields = Order.StructureFields;
        var price = fields.Lines.ByKey(7).UnitPrice;

        // Select before comparing. Only the price can contribute a change.
        // 比較の前に単価を選ぶ。変更として数えるのも単価だけ。
        var prices = schema.Select(price).Compare(before, after);
        var selected = prices.ForDisplay(new StructureStyle());

        // Hide shipping after comparing. Its change still counts.
        // 比較した後に送料を隠す。送料の変更は件数に残る。
        var both = schema.Select(price, fields.Shipping).Compare(before, after);
        var hidden = both.ForDisplay(new StructureStyle().WithMember(fields.Shipping, new() { Hidden = true }));
        var change = prices.Changes.Single();
        if (hidden.After.Values.ToArray() is not [var visible] || visible.Text != selected.After.Values.Single().Text ||
            !both.Changes.Any(c => c.Before?.Value is 1200m && c.After?.Value is 1500.50m))
            throw new InvalidOperationException("Keep the same price visible and the shipping change in the comparison.");

        return $"Unit price · {change.Before!.Value} → {change.After!.Value}\n" +
            $"Select · {selected.ChangeCount} change · {selected.HiddenChangeCount} hidden\n" +
            $"ForDisplay · {hidden.ChangeCount} changes · {hidden.HiddenChangeCount} hidden";
    }
}
