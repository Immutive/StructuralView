using Immutive.StructuralView;

namespace OrderArrays;

[GenerateStructureSchema("cart")]
internal sealed record Cart(int[] Discounts, CartLine[] Lines);
internal sealed record CartLine([property: StructureSchemaKey] int Id, int[] Fees);

internal static class SequenceExample
{
    internal static void Check()
    {
        var before = new Cart([10, 20], [new(7, [2, 3]), new(8, [5, 6])]);
        var after = new Cart([11, 15, 5], [new(8, [9, 7]), new(7, [1, 4])]);
        var fields = Cart.StructureFields;
        var selected = Cart.StructureSchema.Select(
            fields.Discounts.ByIndex(1),
            fields.Lines.ByKey(7).Fees.ByIndex(1));
        var comparison = selected.Compare(before, after);

        if (!comparison.Before.Values.Select(v => v.Value).SequenceEqual([20, 3]) ||
            !comparison.After.Values.Select(v => v.Value).SequenceEqual([15, 4]) ||
            comparison.Changes.Count() != 2)
            throw new InvalidOperationException("Unexpected amounts after reordering.");

        // 元の入力型と各要素の型を保ったまま、位置の指定だけを組み立て直す。
        StructureRepeat<CartLine, int> fees = fields.Lines.Fees;
        var bound = fields.Lines.Source.ByKey(7).Repeat(fees);
        var second = bound.ByIndex(1).Get(fees.Element.GetField<int>());
        var saved = Cart.StructureSchema.Select(second).SaveSelection();
        var restored = Cart.StructureSchema.RestoreSelection(saved);
        var change = restored.Compare(before, after).Changes.Single();
        if (change.Path is not [{ MemberId: "Lines" }, { Key: 7 }, { MemberId: "Fees" }, { Index: 1 }] ||
            !Equals(change.Before?.Value, 3) || !Equals(change.After?.Value, 4))
            throw new InvalidOperationException("Unexpected nested sequence position.");

        var discounts = StructureSchema.Define<Cart>("discounts",
            b => b.RepeatValues<int[], int>("Discounts", cart => cart.Discounts));
        var visitor = new ChangeCount();
        if (!discounts.VisitChanges(before, after with { Discounts = [11, 15] }, ref visitor) || visitor.Modified != 2)
            throw new InvalidOperationException("Unexpected typed scalar changes.");
    }
}
