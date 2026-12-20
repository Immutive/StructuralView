// Input: Quantity on line 7 | 明細 7 の数量
// Try: Add express delivery to the order and an amount to each line. Select only line 7 to skip line 8’s calculation. | 注文に速達料金、各明細に金額を追加します。明細 7 を選ぶと明細 8 の金額は計算されません。
using Immutive.StructuralView;

namespace Scenarios.Case15;

[GenerateStructureSchema("order")]
internal sealed record Order(bool Express, Line[] Lines);
internal sealed record Line([property: StructureSchemaKey] int Id, int Quantity, int UnitPrice);

public static class Example
{
    public static string Run(int input)
    {
        var lines = Order.StructureFields.Lines.Source;
        var quote = Order.StructureSchema
            .Extend(b => b.Scalar("Delivery", order => order.Express ? 25 : 0), out var delivery)
            .Extend(lines, "pricing", b =>
                b.Scalar("Amount", line => checked(line.Quantity * line.UnitPrice)), out var amount);
        var selected = quote.Select(delivery, lines.ByKey(7).Get(amount));

        // Evaluating line 8 would overflow. Matching its key is enough.
        // 明細 8 の金額を求めると桁あふれする。照合にはキーだけで足りる。
        var order = new Order(true, [new(8, 2, int.MaxValue), new(7, input, 50)]);
        var values = selected.Read(order).Values.Select(v => v.Value).ToArray();
        if (values is not [25, int cost] || cost != input * 50)
            throw new InvalidOperationException("Expected delivery and the amount for line 7.");
        return $"Delivery = {values[0]}   Line 7 = {cost}   Total = {25 + cost}";
    }
}
