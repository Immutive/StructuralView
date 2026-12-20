// Input: New shipping fee | 新しい送料
// Try: Restore a saved fee after it moves to Charges. A second use of its ID must fail. | 送料が Charges に移った後も選択を復元します。同じ ID の二重登録は拒否されます。
using Immutive.StructuralView;

namespace Scenarios.Case12;

[GenerateStructureSchema("shipping")]
internal sealed record Estimate(Delivery Delivery);
internal sealed record Delivery(int Fee);

[GenerateStructureSchema("shipping")]
internal sealed record Invoice(Charges Charges);
internal sealed record Charges(int Shipping, int Tax);

public static class Example
{
    public static string Run(int input)
    {
        // Keep the same field ID across the move and rename.
        // 所属先と名前が変わっても項目 ID を維持する。
        const string id = "delivery-fee";
        var oldFee = Estimate.StructureFields.Delivery.Fee;
        var estimate = Estimate.StructureSchema.WithFieldId(oldFee, id);
        var saved = estimate.Select(oldFee).SaveSelection();

        var charges = Invoice.StructureFields.Charges;
        var invoice = Invoice.StructureSchema.WithFieldId(charges.Shipping, id);
        // A column reference identifies the field. Restore the selection to include row selectors too.
        // 項目の参照で列を照合する。行の指定も引き継ぐときは選択を復元する。
        var reference = new StructureFieldReference(estimate.Id, id);
        if (!invoice.TryGetField(reference, out var moved) || moved.MemberId != nameof(Charges.Shipping))
            throw new InvalidOperationException("The saved column no longer identifies shipping.");
        var current = invoice.RestoreSelection(saved).Read(new Invoice(new Charges(input, 2)));
        var fee = current.Values.Single();
        if (fee.Path[0].MemberId != nameof(Invoice.Charges) || !Equals(fee.Value, input))
            throw new InvalidOperationException("The fee did not move with its ID.");
        try { invoice.WithFieldId(charges.Tax, id); }
        catch (ArgumentException)
        {
            return $"Delivery.Fee → {fee.Path} = {fee.Value}   Duplicate ID rejected";
        }
        throw new InvalidOperationException("Two fields share the fee ID.");
    }
}
