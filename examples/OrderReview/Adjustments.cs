using Immutive.StructuralView;

namespace OrderExample;

// 割引額と手数料は並び順で意味が決まる。手数料が未確定なら null を入力する。
[GenerateStructureSchema("adjustments")]
internal sealed record Adjustments(decimal[] Discounts, IReadOnlyList<decimal?> Fees);

internal static class AdjustmentExample
{
    internal static StructureSchema<Adjustments> Define() =>
        StructureSchema.Define<Adjustments>("adjustments", b =>
        {
            b.RepeatValues<decimal[], decimal>("Discounts", x => x.Discounts);
            b.RepeatValues<IReadOnlyList<decimal?>, decimal?>("Fees", x => x.Fees);
        });

    internal static void Check(StructureSchema<Adjustments> schema)
    {
        var fields = Adjustments.StructureFields;
        var saved = Adjustments.StructureSchema.Select(
            fields.Discounts.ByIndex(1), fields.Fees.ByIndex(0)).SaveSelection();
        var selected = schema.RestoreSelection(saved);
        var before = new Adjustments([10m, 20m], [null, 1m]);
        var after = new Adjustments([11m, 15m], [7m, 2m]);
        var result = selected.Compare(before, after);
        if (result.Before.Values.ToArray() is not [{ Value: 20m },
                { Status: StructureValueStatus.Present, Value: null }] ||
            !result.After.Values.Select(v => v.Value).SequenceEqual([15m, 7m]) ||
            result.Changes.Count() != 2)
            throw new InvalidOperationException("2 番目の割引額と先頭の手数料が変わる想定です。");

        var noFees = selected.Read(after with { Fees = [] });
        if (noFees.Values.Last().Status != StructureValueStatus.Missing)
            throw new InvalidOperationException("手数料がない注文と金額が未確定の注文を区別できません。");
    }
}
