using System.Globalization;
using Immutive.StructuralView;

[GenerateStructureView("cart")]
internal sealed record Cart(int Shipping, IReadOnlyList<CartLine> Lines, int[] Discounts);
internal sealed record CartLine(int Id, int UnitPrice, int[] Fees);

internal static class OrderDisplay
{
    internal static string Run(StructureView<Cart> source, StructureRepeat<Cart, CartLine> lines, string? saved = null)
    {
        var before = new Cart(1200, [new(7, 100, [2, 3]), new(8, 25, [5, 6])], [10, 20]);
        var after = new Cart(1500, [new(8, 40, [9, 7]), new(7, 50, [1, 4])], [11, 15, 5]);
        var byId = source.WithKey(lines, lines.Element.Field<int>("Id"), policyId: "line-id");
        var keyed = byId.Repeat(lines);
        var view = byId.Extend(keyed, "pricing", b => b.Scalar("Tax", line => line.UnitPrice / 10));
        if (saved is null)
        {
            var fields = Cart.StructureFields;
            var extended = view.Repeat(lines);
            var line = extended.ByKey(7);
            var tax = extended.Element.Field<int>("Tax");
            var fees = line.Repeat(fields.Lines.Fees);
            var secondFee = fees.ByIndex(1).Get(fees.Element.Field<int>());
            var chosen = view.Select(fields.Shipping, fields.Discounts.ByIndex(1),
                line.Get(fields.Lines.UnitPrice), line.Get(tax), secondFee);
            saved = chosen.SaveSelection();
        }

        var selected = view.RestoreSelection(saved);
        var diff = selected.Compare(before, after);
        var changes = diff.Changes.ToArray();
        if (!diff.After.Values.Select(v => (int)v.Value!).SequenceEqual([1500, 15, 50, 5, 4]) || changes.Length != 5)
            throw new InvalidOperationException("The restored selection read different fields.");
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
        var display = diff.Project(style);
        var visible = display.Rows.Where(r => r.ChangeKind is not null).ToArray();
        if (visible.Length != 4 || display.Notes.Count != 1 ||
            !visible.Any(r => r is { Name: "明細・7・手数料・1", Before.Text: "3", After.Text: "4" }) ||
            !visible.Any(r => r is { Name: "明細・7・税額", Before.Text: "10", After.Text: "5" } &&
                r.After.Path!.Equals(taxPath)) ||
            !visible.Any(r => r is { Name: "割引・1", Before.Text: "20", After.Text: "15" }) ||
            !diff.Changes.SequenceEqual(changes))
            throw new InvalidOperationException("The display changed identity, position, or comparison.");
        var md = diff.RenderMarkdown(style);
        var html = diff.RenderHtml(style);
        foreach (var row in visible)
        {
            if (!md.Contains($"| {row.Name} | {row.Before.Text} | {row.After.Text} | 変更 |") ||
                !html.Contains($">{row.Name}</th><td>{row.Before.Text}</td><td>{row.After.Text}</td>"))
                throw new InvalidOperationException("Different display across outputs.");
            Console.WriteLine($"{row.Name}  {row.Before.Text} → {row.After.Text}  {row.After.Path}");
        }
        Console.WriteLine(display.Notes.Single());
        return saved;
    }
}
