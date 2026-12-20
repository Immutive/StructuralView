using System.Globalization;
using Immutive.StructuralView;

namespace OrderFlow;

[GenerateStructureSchema("cart")]
internal sealed record Cart(int Shipping, IReadOnlyList<CartLine> Lines, int[] Discounts);
internal sealed record CartLine(int Id, int UnitPrice, int[] Fees);

internal static class OrderExample
{
    internal static string Run(StructureSchema<Cart> source, StructureRepeat<Cart, CartLine> lines, string? saved = null)
    {
        var before = new Cart(1200, [new(7, 100, [2, 3]), new(8, 25, [5, 6])], [10, 20]);
        var after = new Cart(1500, [new(8, 40, [9, 7]), new(7, 50, [1, 4])], [11, 15, 5]);
        var byId = source.WithKey(lines, lines.Element.GetField<int>("Id"), policyId: "line-id");
        var keyed = byId.GetRepeat(lines);
        var schema = byId.Extend(keyed, "pricing", b => b.Scalar("Tax", line => line.UnitPrice / 10), out var tax);
        var reference = schema.GetDescendants().Single(f => f.MemberId == "Tax").Reference;
        if (reference.SchemaId != "pricing" || !schema.TryGetField(reference, out var item)
            || item.MemberId != "Tax" || byId.TryGetField(reference, out _))
            throw new InvalidOperationException($"Cannot find the added tax column: {reference}");
        if (saved is null)
        {
            var fields = Cart.StructureFields;
            var extended = schema.GetRepeat(lines);
            var line = extended.ByKey(7);
            if (tax.Id != extended.Element.GetField<int>("Tax").Id)
                throw new InvalidOperationException("The returned field and the tax lookup must agree.");
            var fees = line.Repeat(fields.Lines.Fees);
            var secondFee = fees.ByIndex(1).Get(fees.Element.GetField<int>());
            var chosen = schema.Select(fields.Shipping, fields.Discounts.ByIndex(1),
                line.Get(fields.Lines.UnitPrice), line.Get(tax), secondFee);
            saved = chosen.SaveSelection();
        }

        var selected = schema.RestoreSelection(saved);
        var comparison = selected.Compare(before, after);
        var changes = comparison.Changes.ToArray();
        if (selected.SaveSelection() != saved || changes.Length != 5 ||
            !comparison.After.Values.Select(v => (int)v.Value!).SequenceEqual([1500, 15, 50, 5, 4]))
            throw new InvalidOperationException("The restored selection must retain its scope, order and match policy.");

        var shipping = changes.Single(c => c.Path is [{ MemberId: "Shipping" }]);
        var taxPath = changes.Single(c => c.Path[^1].MemberId == "Tax").Path;
        var ja = CultureInfo.GetCultureInfo("ja-JP");
        var style = new StructureStyle { UICulture = ja, Culture = ja, HiddenPaths = [shipping.Path], PathSeparator = "・" }
            .WithPath(taxPath.Parent!, new() { Flatten = true })
            .WithPath(taxPath, new() { Label = _ => "税額" })
            .WithMember<Cart>("Lines", new() { Label = _ => "明細" })
            .WithMember<CartLine>("UnitPrice", new() { Label = _ => "単価" })
            .WithMember<CartLine>("Fees", new() { Label = _ => "手数料" })
            .WithMember<Cart>("Discounts", new() { Label = _ => "割引" });
        var markdown = comparison.RenderMarkdown(style);
        var html = comparison.RenderHtml(style);
        foreach (var (name, oldAmount, newAmount) in new[]
                 { ("割引・1", 20, 15), ("明細・7・手数料・1", 3, 4), ("明細・7・単価", 100, 50), ("明細・7・税額", 10, 5) })
        {
            if (!markdown.Contains($"| {name} | {oldAmount} | {newAmount} | 変更 |", StringComparison.Ordinal) ||
                !html.Contains($">{name}</th><td>{oldAmount}</td><td>{newAmount}</td>", StringComparison.Ordinal))
                throw new InvalidOperationException("The displayed values must match across outputs.");
        }
        if (!markdown.Contains("非表示の差分は1件です。", StringComparison.Ordinal) ||
            !comparison.Changes.SequenceEqual(changes) || !comparison.After.Values.Any(v => v.Path.Equals(shipping.Path) && v.Value is 1500))
            throw new InvalidOperationException("Omitting shipping from display must keep the original change.");

        var other = source.WithKey(lines, lines.Element.GetField<int>("Id"), policyId: "changed-id");
        var changed = other.Extend(other.GetRepeat(lines), "pricing", b => b.Scalar("Tax", line => line.UnitPrice / 10));
        try { changed.RestoreSelection(saved); }
        catch (ArgumentException ex) when (ex.Message.Contains("matching rule", StringComparison.Ordinal)) { return saved; }
        throw new InvalidOperationException("Changing the matching rule must invalidate the saved selection.");
    }
}
